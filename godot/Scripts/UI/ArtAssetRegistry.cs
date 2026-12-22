using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Centralized art &amp; dual-state shader registry.
/// Resolves textures in strict override order: .png (RTX 4090 Flux) -> .jpg (Nano Banana) -> .svg (built-in ink-wash),
/// with exact-ID lookup first and smart category fallback so future Flux batch outputs plug in with zero code edits.
/// </summary>
public static class ArtAssetRegistry
{
    private const string ArtRoot = "res://Assets/Art/";
    private const string DualStateShaderPath = "res://Shaders/dual_state_ink_mutation.gdshader";
    private const string CosmicVeilShaderPath = "res://Shaders/cosmic_veil_post.gdshader";

    private static readonly Dictionary<string, Texture2D?> TextureCache = new(StringComparer.Ordinal);
    private static Shader? _dualStateShader;
    private static Shader? _cosmicVeilShader;

    public static Texture2D? GetBackgroundTexture(string backgroundKey)
        => LoadByStem($"Backgrounds/{backgroundKey}");

    public static Texture2D? GetBackgroundEldritchTexture(string backgroundKey)
        => LoadByStem($"Backgrounds/{backgroundKey}_eldritch");

    public static Texture2D? GetHeroTexture()
        => LoadByStem("Characters/hero_wuxia_wanderer");

    public static Texture2D? GetEnemyTexture(string enemyId, string role = "NORMAL")
    {
        string cleanId = NormalizeEnemyId(enemyId);
        Texture2D? exact = LoadByStem($"Enemies/{cleanId}");
        if (exact is not null) return exact;

        return role.ToUpperInvariant() switch
        {
            "BOSS" => LoadByStem("Enemies/boss_08_qingfeng"),
            "ELITE" => LoadByStem("Enemies/enemy_06_discipline_elder"),
            _ => LoadByStem("Enemies/enemy_01_sword_boy"),
        };
    }

    public static Texture2D? GetEnemyEldritchTexture(string enemyId, string role = "NORMAL")
    {
        string cleanId = NormalizeEnemyId(enemyId);
        return LoadByStem($"Enemies/{cleanId}_eldritch");
    }

    private static string NormalizeEnemyId(string enemyId)
    {
        string cleanId = enemyId.Split('#')[0];
        if (cleanId == "enemy_qc_wooden_puppet" || cleanId == "dummy_qingcheng_puppet")
            return "enemy_04_wooden_puppet";
        if (cleanId == "enemy_qc_sword_boy")
            return "enemy_01_sword_boy";
        return cleanId;
    }

    public static Texture2D? GetCardTexture(
        string cardId,
        string archetype,
        string cardType,
        bool isUltimate,
        bool isPollution)
    {
        Texture2D? exact = LoadByStem($"Cards/{cardId}");
        if (exact is not null) return exact;

        if (isPollution) return LoadByStem("Cards/card_pollution_whisper");
        if (isUltimate) return LoadByStem("Cards/card_ultimate_sky");

        string ct = cardType.ToUpperInvariant();
        if (ct == "PARRY") return LoadByStem("Cards/card_parry_stance");
        if (ct is "SKILL" or "POWER") return LoadByStem("Cards/card_skill_qi");

        bool isCommoner = string.Equals(archetype, "COMMONER", StringComparison.OrdinalIgnoreCase)
            || cardId.StartsWith("sj_", StringComparison.OrdinalIgnoreCase)
            || string.Equals(cardId, "base_strike", StringComparison.OrdinalIgnoreCase);
        return LoadByStem(isCommoner ? "Cards/card_attack_commoner" : "Cards/card_attack_sword");
    }

    public static ShaderMaterial? CreateDualStateMaterial(float mutationAmount = 0f, bool purifyMode = false, Texture2D? eldritchTex = null)
    {
        if (_dualStateShader is null && ResourceLoader.Exists(DualStateShaderPath))
        {
            _dualStateShader = GD.Load<Shader>(DualStateShaderPath);
        }

        if (_dualStateShader is null) return null;

        var mat = new ShaderMaterial { Shader = _dualStateShader };
        UpdateDualStateMaterial(mat, mutationAmount, purifyMode, eldritchTex);
        return mat;
    }

    public static void UpdateDualStateMaterial(Material? material, float mutationAmount, bool purifyMode = false, Texture2D? eldritchTex = null)
    {
        if (material is ShaderMaterial sm)
        {
            sm.SetShaderParameter("mutation_amount", Mathf.Clamp(mutationAmount, 0f, 1f));
            sm.SetShaderParameter("purify_mode", purifyMode ? 1f : 0f);
            if (eldritchTex is not null)
            {
                sm.SetShaderParameter("eldritch_tex", eldritchTex);
                sm.SetShaderParameter("has_eldritch_tex", 1f);
            }
            else
            {
                sm.SetShaderParameter("has_eldritch_tex", 0f);
            }
        }
    }

    public static ShaderMaterial? CreateCosmicVeilMaterial(float insightRatio = 0f)
    {
        if (_cosmicVeilShader is null && ResourceLoader.Exists(CosmicVeilShaderPath))
        {
            _cosmicVeilShader = GD.Load<Shader>(CosmicVeilShaderPath);
        }

        if (_cosmicVeilShader is null) return null;

        var mat = new ShaderMaterial { Shader = _cosmicVeilShader };
        mat.SetShaderParameter("insight_ratio", Mathf.Clamp(insightRatio, 0f, 1f));
        return mat;
    }

    public static void UpdateCosmicVeilMaterial(Material? material, float insightRatio)
    {
        if (material is ShaderMaterial sm)
        {
            sm.SetShaderParameter("insight_ratio", Mathf.Clamp(insightRatio, 0f, 1f));
        }
    }

    private static Texture2D? LoadByStem(string relativeStem)
    {
        if (TextureCache.TryGetValue(relativeStem, out Texture2D? cached))
        {
            return cached;
        }

        string[] extensions = [".png", ".jpg", ".svg"];
        foreach (string ext in extensions)
        {
            string resPath = ArtRoot + relativeStem + ext;
            if (!Godot.FileAccess.FileExists(resPath) && !ResourceLoader.Exists(resPath))
            {
                continue;
            }

            Texture2D? tex = TryLoadTexture(resPath, ext);
            if (tex is not null)
            {
                TextureCache[relativeStem] = tex;
                return tex;
            }
        }

        TextureCache[relativeStem] = null;
        return null;
    }

    private static Texture2D? TryLoadTexture(string resPath, string ext)
    {
        if (ResourceLoader.Exists(resPath))
        {
            Texture2D? loaded = GD.Load<Texture2D>(resPath);
            if (loaded is not null) return loaded;
        }

        if (!Godot.FileAccess.FileExists(resPath)) return null;

        byte[] bytes = Godot.FileAccess.GetFileAsBytes(resPath);
        if (bytes.Length == 0) return null;

        var img = new Image();
        Error err = ext switch
        {
            ".png" => img.LoadPngFromBuffer(bytes),
            ".jpg" => img.LoadJpgFromBuffer(bytes),
            ".svg" => img.LoadSvgFromBuffer(bytes),
            _ => Error.Failed,
        };

        return err == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
    }
}
