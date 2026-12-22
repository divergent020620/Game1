using System;
using System.IO;
using Godot;
using WenJianLu.Core.Data;
using WenJianLu.Core.Encounters;
using WenJianLu.Core.Meta;
using WenJianLu.Core.Persistence;
using WenJianLu.Core.Run;

/// <summary>
/// Unified top-level playable flow controller hosted by Main.tscn (interactive mode):
/// TempleGreybox (meta_save.json) <-> RunGreybox (Act 1 connected map + embedded StS2 CombatGreybox + auto run_state.json)
/// <-> Post-run Temple settlement. Zero image/art generation.
/// </summary>
public partial class GameFlowController : Control
{
    private CardCatalog _starterCards = null!;
    private CardCatalog _mergedCards = null!;
    private CardCatalog _qingChengCards = null!;
    private CardCatalog _commonerCards = null!;
    private EnemyCatalog _act1Enemies = null!;
    private KungFuCatalog _kungFus = null!;
    private EncounterCatalog _act1Encounters = null!;

    private string _saveDir = string.Empty;
    private MetaSaveData _meta = new();
    private RunController? _activeRun;

    private TempleGreyboxController? _templeView;
    private RunGreyboxController? _runView;

    private string MetaSavePath => Path.Combine(_saveDir, "meta_save.json");
    private string RunStatePath => Path.Combine(_saveDir, "run_state.json");

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (string.IsNullOrWhiteSpace(_saveDir))
        {
            _saveDir = ProjectSettings.GlobalizePath("user://saves");
        }
        Directory.CreateDirectory(_saveDir);
        LoadCatalogs();
        LoadOrCreateMeta();
        BuildViews();
        ShowTemple("欢迎回到山脚破庙：可打通经脉、解锁藏经阁配装，再下山讨薪。");
    }

    public void SetSaveDirectoryForTest(string dir)
    {
        _saveDir = dir;
        Directory.CreateDirectory(_saveDir);
    }

    /// <summary>
    /// Variant-safe end-to-end headless verifier called by TestGameFlowLayout.gd:
    /// Temple -> New Run -> Connected Map -> Embedded Combat play + potion -> Loot -> Auto-save & reload -> Settlement back to Temple.
    /// </summary>
    public Godot.Collections.Dictionary RunGameFlowEndToEndDemoAndAssertState()
    {
        var result = new Godot.Collections.Dictionary
        {
            ["ok"] = false,
            ["savedRunExists"] = false,
            ["restoredHashMatch"] = false,
            ["settledCompletedRuns"] = 0,
            ["error"] = ""
        };

        string tempDir = Path.Combine(Path.GetTempPath(), "wenjianlu_flow_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            SetSaveDirectoryForTest(tempDir);
            _meta = new MetaSaveData();
            _meta.Currencies.CombatInsight = 500;
            MeridianService.TryUnlockNextTier(_meta, MeridianService.IdRen, out _);
            SaveMeta();

            // 1. Start new run from Temple
            StartNewRunFromTemple(2026055UL);
            if (_activeRun is null || !_activeRun.HasActiveRun)
            {
                result["error"] = "Failed to start new run from Temple.";
                return result;
            }

            // 2. Select Row 0 combat node -> enters embedded StS2 combat
            string startNode = _activeRun.GetSelectableNodeIds()[0];
            _activeRun.SelectMapNode(startNode);
            _runView!.AttachRunController(_activeRun, OnReturnToTempleRequested, SaveRunSnapshotIfAtNodeBoundary);

            // Play one card manually if possible, then resolve combat cleanly
            if (_activeRun.ActiveCombat is not null)
            {
                var snap = _activeRun.ActiveCombat.GetSnapshot();
                if (snap.Hand.Count > 0)
                {
                    var view = _activeRun.ActiveCombat.GetEffectiveCardView(snap.Hand[0], 0);
                    if (!view.Unplayable && snap.Player.CurrentQi >= view.Cost)
                    {
                        _activeRun.ActiveCombat.PlayCard(snap.Hand[0].InstanceId, view.RequiresEnemyTarget ? 0 : null);
                    }
                }
                _activeRun.RunAutomatedBotCombat();
            }

            if (_activeRun.State.Phase == RunPhase.CombatReward)
            {
                _activeRun.ClaimRewardSilver();
                _activeRun.ClaimRewardPotion();
                _activeRun.ChooseCardReward(0);
            }

            // 3. Trigger node-boundary auto-save & verify resume restores exact hash
            SaveRunSnapshotIfAtNodeBoundary();
            bool savedExists = File.Exists(RunStatePath);
            result["savedRunExists"] = savedExists;
            string preHash = _activeRun.ComputeRunHash();

            ResumeSavedRunFromTemple();
            string postHash = _activeRun?.ComputeRunHash() ?? "";
            bool hashMatch = !string.IsNullOrEmpty(preHash) && string.Equals(preHash, postHash, StringComparison.Ordinal);
            result["restoredHashMatch"] = hashMatch;

            // 4. Settle run back to Temple
            SettleActiveRunAndReturnToTemple();
            result["settledCompletedRuns"] = _meta.NarrativeFlags.CompletedRuns;

            bool allOk = savedExists && hashMatch && _meta.NarrativeFlags.CompletedRuns >= 1 && !File.Exists(RunStatePath);
            result["ok"] = allOk;
            if (!allOk)
            {
                result["error"] = $"GameFlow demo failed: saved={savedExists}, hashMatch={hashMatch}, runs={_meta.NarrativeFlags.CompletedRuns}";
            }
            return result;
        }
        catch (Exception ex)
        {
            result["error"] = $"{ex.GetType().Name}: {ex.Message}";
            return result;
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private void LoadCatalogs()
    {
        _starterCards = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_starter.json"));
        CardCatalog s2 = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_sprint2.json"));
        _qingChengCards = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_qingcheng.json"));
        _commonerCards = JsonDataLoader.LoadCardsFromJson(ReadRequiredJson("res://Data/cards_commoner.json"));
        _mergedCards = JsonDataLoader.MergeCardCatalogs(_starterCards, s2, _qingChengCards, _commonerCards);
        _act1Enemies = JsonDataLoader.LoadEnemiesFromJson(ReadRequiredJson("res://Data/enemies_act1.json"));
        _kungFus = KungFuDataLoader.LoadFromJson(ReadRequiredJson("res://Data/kungfu.json"));
        _act1Encounters = EncounterDataLoader.LoadFromJson(ReadRequiredJson("res://Data/encounters_act1.json"));
    }

    private void LoadOrCreateMeta()
    {
        if (File.Exists(MetaSavePath) || File.Exists(AtomicJsonStorage.GetBackupPath(MetaSavePath)))
        {
            try
            {
                _meta = MetaSaveSerializer.LoadFromFile(MetaSavePath).Data;
                return;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[WenJianLu] Failed to load meta_save.json, starting fresh: {ex.Message}");
            }
        }
        _meta = new MetaSaveData();
    }

    private void SaveMeta()
    {
        Directory.CreateDirectory(_saveDir);
        MetaSaveSerializer.SaveToFile(MetaSavePath, _meta);
    }

    private void BuildViews()
    {
        _templeView = new TempleGreyboxController { Name = "TempleView" };
        AddChild(_templeView);

        _runView = new RunGreyboxController { Name = "RunView", Visible = false };
        AddChild(_runView);
    }

    private void ShowTemple(string? banner = null)
    {
        bool hasSavedRun = File.Exists(RunStatePath) || File.Exists(AtomicJsonStorage.GetBackupPath(RunStatePath));
        _runView!.Visible = false;
        _templeView!.Visible = true;
        _templeView.BindMetaAndCallbacks(
            _meta,
            hasSavedRun,
            onSaveMeta: SaveMeta,
            onStartNewRun: () => StartNewRunFromTemple((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
            onResumeSavedRun: ResumeSavedRunFromTemple,
            bannerMessage: banner);
    }

    private void StartNewRunFromTemple(ulong seed)
    {
        SaveMeta();
        _activeRun = new RunController(_mergedCards, _qingChengCards, _commonerCards, _act1Enemies, _kungFus, _act1Encounters);
        _activeRun.StartNewRunWithMeta(seed, _meta, _starterCards);
        SaveRunSnapshotIfAtNodeBoundary();
        ShowRunView();
    }

    private void ResumeSavedRunFromTemple()
    {
        SaveLoadOutcome<RunStateSnapshot> loaded = RunStateSerializer.LoadFromFile(RunStatePath);
        _activeRun = new RunController(_mergedCards, _qingChengCards, _commonerCards, _act1Enemies, _kungFus, _act1Encounters);
        _activeRun.RestoreFromSnapshot(loaded.Data);
        ShowRunView();
    }

    private void ShowRunView()
    {
        if (_activeRun is null) return;
        _templeView!.Visible = false;
        _runView!.Visible = true;
        _runView.AttachRunController(_activeRun, OnReturnToTempleRequested, SaveRunSnapshotIfAtNodeBoundary);
    }

    private void SaveRunSnapshotIfAtNodeBoundary()
    {
        if (_activeRun is null || !_activeRun.HasActiveRun) return;
        if (_activeRun.State.Phase is RunPhase.InCombat or RunPhase.Victory or RunPhase.Defeat) return;
        Directory.CreateDirectory(_saveDir);
        RunStateSerializer.SaveToFile(RunStatePath, _activeRun.CaptureNodeSnapshot());
    }

    private void OnReturnToTempleRequested()
    {
        if (_activeRun is not null && _activeRun.HasActiveRun)
        {
            if (_activeRun.State.Phase is RunPhase.Victory or RunPhase.Defeat)
            {
                SettleActiveRunAndReturnToTemple();
                return;
            }

            SaveRunSnapshotIfAtNodeBoundary();
        }
        ShowTemple("已暂存当前征程至 run_state.json，随时可点击「继续征程」回到大地图。");
    }

    private void SettleActiveRunAndReturnToTemple()
    {
        if (_activeRun is null || !_activeRun.HasActiveRun)
        {
            ShowTemple();
            return;
        }

        TempleSettlementReport report = TempleSettlementService.SettleRun(_meta, _activeRun.State);
        SaveMeta();
        AtomicJsonStorage.DeleteWithBackups(RunStatePath);
        _activeRun = null;

        string outcomeText = report.Outcome == RunPhase.Victory ? "第一幕讨薪大捷" : "败退破庙";
        ShowTemple($"{outcomeText}结算：实战感悟 +{report.CombatInsightGained}，武学残卷 +{report.MartialScrollsGained}（高窥真加成 +{report.HighInsightBonusScrolls}）。");
    }

    private static string ReadRequiredJson(string resPath)
    {
        using Godot.FileAccess? file = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
        if (file is null) throw new FileNotFoundException($"Missing Godot resource: {resPath}");
        return file.GetAsText();
    }
}
