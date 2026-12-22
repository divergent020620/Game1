using Godot;

public partial class Main : Node
{
    private CombatEventBridge? _eventBridge;

    public override void _Ready()
    {
        _eventBridge = GetNode<CombatEventBridge>("CombatEventBridge");
        _eventBridge.CombatEventConsumed += OnCombatEventConsumed;
        _eventBridge.SmokeRunCompleted += OnSmokeRunCompleted;

        if (DisplayServer.GetName() == "headless")
        {
            _eventBridge.RunDeterministicSmokeDemo(202601, 3);
            return;
        }

        PackedScene? greyboxScene = GD.Load<PackedScene>("res://Scenes/CombatGreybox.tscn");
        if (greyboxScene is not null)
        {
            var uiLayer = new CanvasLayer { Name = "GreyboxUiLayer" };
            AddChild(uiLayer);
            Control uiRoot = greyboxScene.Instantiate<Control>();
            uiLayer.AddChild(uiRoot);
        }
    }

    public override void _ExitTree()
    {
        if (_eventBridge is null || !GodotObject.IsInstanceValid(_eventBridge))
        {
            return;
        }

        _eventBridge.CombatEventConsumed -= OnCombatEventConsumed;
        _eventBridge.SmokeRunCompleted -= OnSmokeRunCompleted;
        _eventBridge = null;
    }

    private void OnCombatEventConsumed(long sequence, int turnNumber, string eventType, string summary)
    {
        GD.Print($"[WenJianLu] Main observed event #{sequence} turn={turnNumber} type={eventType}");
    }

    private void OnSmokeRunCompleted(ulong seed, int turnsPlayed, string outcome, int totalEvents, string stateHash)
    {
        GD.Print($"[WenJianLu] Main observed smoke completion seed={seed} turns={turnsPlayed} outcome={outcome} events={totalEvents} hash={stateHash}");
    }
}
