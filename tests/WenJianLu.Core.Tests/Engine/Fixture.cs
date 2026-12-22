using WenJianLu.Core.Data;

namespace WenJianLu.Core.Tests;

internal static class Fixture
{
    public static CardDefinition Card(string id = "hit", int cost = 1, params CardEffectDefinition[] effects) => new(id, "NONE", "BASIC", "SKILL", "NONE", "NONE", false, "NONE", new(id, "", "", cost, effects), null);
    public static EnemyDefinition Enemy(int hp = 100, int damage = 0, int block = 0) => new("dummy", 1, "DUMMY", hp, 6, "dummy", "dummy", [new(0, new("intent", "FAST", damage, block), null)]);
    public static string DataPath(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "WenJianLu.sln"))) directory = directory.Parent;
        return Path.Combine(directory!.FullName, "godot", "Data", file);
    }
    public static IReadOnlyList<CardDefinition> StarterDeck() => StarterDeckBuilder.BuildStarterDeck(JsonDataLoader.LoadCardsFromFile(DataPath("cards_starter.json")));
    public static EnemyDefinition Dummy() => JsonDataLoader.LoadEnemiesFromFile(DataPath("enemies_dummy.json")).EnemiesById["dummy_qingcheng_puppet"];
}
