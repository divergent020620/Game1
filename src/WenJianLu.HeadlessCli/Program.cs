using System.Globalization;
using System.Text;
using WenJianLu.Core.Data;

namespace WenJianLu.HeadlessCli;

/// <summary>Command-line entry point: parses options, resolves data files, and runs the deterministic replay.</summary>
internal static class Program
{
    public const ulong DefaultSeed = 202601UL;
    public const int DefaultTurns = 3;
    public const int DefaultBotRuns = 1000;

    public static int Main(string[] args)
    {
        // Render Chinese card/enemy names correctly when stdout is attached to a Windows console.
        try { Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false); }
        catch (IOException) { /* redirected or unavailable console: keep the default encoding */ }

        if (!CliOptions.TryParse(args, out var options, out var error))
        {
            Console.Error.WriteLine($"error: {error}");
            Console.Error.WriteLine();
            Console.Error.WriteLine(CliOptions.Usage);
            return CliOptions.InvalidArgumentsExitCode;
        }

        if (options.ShowHelp)
        {
            Console.WriteLine(CliOptions.Usage);
            return 0;
        }

        if (!DataDirectoryLocator.TryResolve(options.DataDirectory, options.Scenario, out string dataDirectory, out error))
        {
            Console.Error.WriteLine($"error: {error}");
            return 1;
        }

        try
        {
            return HeadlessReplay.Run(options, dataDirectory);
        }
        catch (DataValidationException exception)
        {
            Console.Error.WriteLine($"error: {exception.Message}");
            return 1;
        }
        catch (IOException exception)
        {
            Console.Error.WriteLine($"error: failed to read data files: {exception.Message}");
            return 1;
        }
        catch (UnauthorizedAccessException exception)
        {
            Console.Error.WriteLine($"error: cannot access data files: {exception.Message}");
            return 1;
        }
    }
}

internal enum CliScenario
{
    Sprint1,
    Sprint2,
    Sprint3Bot,
    Sprint4Run,
    Sprint5Meta,
    Sprint5BBalance,
}

internal sealed record CliOptions(ulong Seed, int Turns, int Runs, string Archetype, string? DataDirectory, bool ShowHelp, CliScenario Scenario)
{
    public const int InvalidArgumentsExitCode = 2;

    public const string Usage = """
        Usage: WenJianLu.HeadlessCli [options]
          --scenario <name>    Scenario to run: sprint1, sprint2, sprint3-bot, sprint4-run, sprint5-meta, or sprint5b-balance
          --seed <ulong>       Master RNG seed for deterministic simulation (default: 202601)
          --turns <int>        Maximum number of full player turns (default: 3; sprint1 only)
          --runs <int>         Number of simulated combats for sprint3-bot (default: 1000)
          --archetype <name>   Archetype for sprint4-run: qingcheng (default) or commoner
          --data-dir <path>    Directory holding godot/Data JSON files
          -h, --help           Show this help

        Examples:
          dotnet run --project src/WenJianLu.HeadlessCli -- --seed 202601 --turns 3
          dotnet run --project src/WenJianLu.HeadlessCli -- --scenario sprint2 --seed 202602
          dotnet run --project src/WenJianLu.HeadlessCli -- --scenario sprint3-bot --runs 1000 --seed 202603
          dotnet run --project src/WenJianLu.HeadlessCli -- --scenario sprint4-run --seed 202604 --archetype qingcheng
          dotnet run --project src/WenJianLu.HeadlessCli -- --scenario sprint5-meta --seed 202605
        """;

    public static bool TryParse(string[] args, out CliOptions options, out string? error)
    {
        ulong seed = Program.DefaultSeed;
        int turns = Program.DefaultTurns;
        int runs = Program.DefaultBotRuns;
        string archetype = "QINGCHENG";
        string? dataDirectory = null;
        bool showHelp = false;
        CliScenario scenario = CliScenario.Sprint1;

        options = new CliOptions(seed, turns, runs, archetype, null, false, scenario);
        error = null;

        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];
            string name = argument;
            string? inlineValue = null;

            if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                int separator = argument.IndexOf('=');
                if (separator > 2)
                {
                    name = argument[..separator];
                    inlineValue = argument[(separator + 1)..];
                }
            }

            switch (name)
            {
                case "-h":
                case "--help":
                    if (inlineValue is not null)
                    {
                        error = $"option '{name}' does not take a value";
                        return false;
                    }
                    showHelp = true;
                    break;

                case "--scenario":
                    if (!TryReadValue(args, ref index, name, inlineValue, out string scenarioText, out error)) return false;
                    if (!TryParseScenario(scenarioText, out scenario))
                    {
                        error = $"invalid --scenario value '{scenarioText}': expected 'sprint1', 'sprint2', 'sprint3-bot', 'sprint4-run', or 'sprint5-meta'";
                        return false;
                    }
                    break;

                case "--archetype":
                    if (!TryReadValue(args, ref index, name, inlineValue, out string archText, out error)) return false;
                    string normArch = archText.Trim().ToUpperInvariant();
                    if (normArch is not ("QINGCHENG" or "COMMONER"))
                    {
                        error = $"invalid --archetype value '{archText}': expected 'qingcheng' or 'commoner'";
                        return false;
                    }
                    archetype = normArch;
                    break;

                case "--runs":
                    if (!TryReadValue(args, ref index, name, inlineValue, out string runsText, out error)) return false;
                    if (!int.TryParse(runsText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out runs) || runs < 1)
                    {
                        error = $"invalid --runs value '{runsText}': expected an integer >= 1";
                        return false;
                    }
                    break;

                case "--seed":
                    if (!TryReadValue(args, ref index, name, inlineValue, out string seedText, out error)) return false;
                    if (!ulong.TryParse(seedText, NumberStyles.None, CultureInfo.InvariantCulture, out seed))
                    {
                        error = $"invalid --seed value '{seedText}': expected an unsigned 64-bit integer";
                        return false;
                    }
                    break;

                case "--turns":
                    if (!TryReadValue(args, ref index, name, inlineValue, out string turnsText, out error)) return false;
                    if (!int.TryParse(turnsText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out turns) || turns < 1)
                    {
                        error = $"invalid --turns value '{turnsText}': expected an integer >= 1";
                        return false;
                    }
                    break;

                case "--data-dir":
                    if (!TryReadValue(args, ref index, name, inlineValue, out string dataDirText, out error)) return false;
                    if (string.IsNullOrWhiteSpace(dataDirText))
                    {
                        error = "--data-dir requires a non-empty path";
                        return false;
                    }
                    dataDirectory = dataDirText;
                    break;

                default:
                    error = argument.StartsWith("-", StringComparison.Ordinal)
                        ? $"unknown option '{argument}'"
                        : $"unexpected positional argument '{argument}'";
                    return false;
            }
        }

        options = new CliOptions(seed, turns, runs, archetype, dataDirectory, showHelp, scenario);
        return true;
    }

    private static bool TryParseScenario(string text, out CliScenario scenario)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "sprint1":
                scenario = CliScenario.Sprint1;
                return true;
            case "sprint2":
                scenario = CliScenario.Sprint2;
                return true;
            case "sprint3-bot":
                scenario = CliScenario.Sprint3Bot;
                return true;
            case "sprint4-run":
                scenario = CliScenario.Sprint4Run;
                return true;
            case "sprint5-meta":
                scenario = CliScenario.Sprint5Meta;
                return true;
            case "sprint5b-balance":
                scenario = CliScenario.Sprint5BBalance;
                return true;
            default:
                scenario = CliScenario.Sprint1;
                return false;
        }
    }

    private static bool TryReadValue(string[] args, ref int index, string name, string? inlineValue,
        out string value, out string? error)
    {
        if (inlineValue is not null)
        {
            value = inlineValue;
            error = null;
            return true;
        }

        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            error = $"option '{name}' requires a value";
            return false;
        }

        value = args[++index];
        error = null;
        return true;
    }
}

internal static class DataDirectoryLocator
{
    public const string CardsFileName = "cards_starter.json";
    public const string EnemiesFileName = "enemies_dummy.json";
    public const string Sprint2CardsFileName = "cards_sprint2.json";
    public const string Sprint2EnemiesFileName = "enemies_sprint2.json";
    public const string QingChengCardsFileName = "cards_qingcheng.json";
    public const string CommonerCardsFileName = "cards_commoner.json";
    public const string KungFuFileName = "kungfu.json";
    public const string Act1EnemiesFileName = "enemies_act1.json";
    public const string Act1EncountersFileName = "encounters_act1.json";

    public static bool TryResolve(string? explicitDirectory, CliScenario scenario, out string dataDirectory, out string error)
    {
        string[] requiredFiles = scenario switch
        {
            CliScenario.Sprint2 => [Sprint2CardsFileName, Sprint2EnemiesFileName],
            CliScenario.Sprint3Bot => [Sprint2CardsFileName, QingChengCardsFileName, CommonerCardsFileName, Sprint2EnemiesFileName, KungFuFileName],
            CliScenario.Sprint4Run => [Sprint2CardsFileName, QingChengCardsFileName, CommonerCardsFileName, Act1EnemiesFileName, KungFuFileName, Act1EncountersFileName],
            CliScenario.Sprint5Meta => [CardsFileName, Sprint2CardsFileName, QingChengCardsFileName, CommonerCardsFileName, Act1EnemiesFileName, KungFuFileName, Act1EncountersFileName],
            CliScenario.Sprint5BBalance => [CardsFileName, Sprint2CardsFileName, QingChengCardsFileName, CommonerCardsFileName, Act1EnemiesFileName, KungFuFileName, Act1EncountersFileName],
            _ => [CardsFileName, EnemiesFileName],
        };

        if (!string.IsNullOrWhiteSpace(explicitDirectory))
        {
            string fullPath = Path.GetFullPath(explicitDirectory);
            if (!IsDataDirectory(fullPath, requiredFiles))
            {
                dataDirectory = string.Empty;
                error = $"'{explicitDirectory}' does not contain required files: {string.Join(", ", requiredFiles)}.";
                return false;
            }

            dataDirectory = fullPath;
            error = string.Empty;
            return true;
        }

        // dotnet run keeps the shell's working directory, but also check the binary location so the
        // CLI still finds the data when launched from a published output folder.
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            DirectoryInfo? current = new(start);
            while (current is not null)
            {
                string candidate = Path.Combine(current.FullName, "godot", "Data");
                if (IsDataDirectory(candidate, requiredFiles))
                {
                    dataDirectory = candidate;
                    error = string.Empty;
                    return true;
                }
                current = current.Parent;
            }
        }

        dataDirectory = string.Empty;
        error = $"could not locate godot/Data containing {string.Join(", ", requiredFiles)} from the current directory or its parents; pass --data-dir <path>.";
        return false;
    }

    private static bool IsDataDirectory(string path, IReadOnlyList<string> requiredFiles)
        => Directory.Exists(path) && requiredFiles.All(f => File.Exists(Path.Combine(path, f)));
}
