using System.Globalization;
using System.Text;
using WenJianLu.Core.Data;

namespace WenJianLu.HeadlessCli;

/// <summary>Command-line entry point: parses options, resolves data files, and runs the deterministic replay.</summary>
internal static class Program
{
    public const ulong DefaultSeed = 202601UL;
    public const int DefaultTurns = 3;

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
}

internal sealed record CliOptions(ulong Seed, int Turns, string? DataDirectory, bool ShowHelp, CliScenario Scenario)
{
    public const int InvalidArgumentsExitCode = 2;

    public const string Usage = """
        Usage: WenJianLu.HeadlessCli [options]
          --scenario <name>   Scenario to run: sprint1 (default seeded starter combat) or
                              sprint2 (fixed demo of combo / parry-stagger / insight 60 / ledger)
          --seed <ulong>      Master RNG seed for deterministic combat (default: 202601)
          --turns <int>       Maximum number of full player turns to play, must be >= 1 (default: 3; sprint1 only)
          --data-dir <path>   Directory holding cards_starter.json + enemies_dummy.json (sprint1) or
                              cards_sprint2.json + enemies_sprint2.json (sprint2)
                              (default: auto-detect godot/Data from the current directory upwards)
          -h, --help          Show this help

        Examples:
          dotnet run --project src/WenJianLu.HeadlessCli -- --seed 202601 --turns 3
          dotnet run --project src/WenJianLu.HeadlessCli -- --scenario sprint2 --seed 202602
        """;

    public static bool TryParse(string[] args, out CliOptions options, out string? error)
    {
        ulong seed = Program.DefaultSeed;
        int turns = Program.DefaultTurns;
        string? dataDirectory = null;
        bool showHelp = false;
        CliScenario scenario = CliScenario.Sprint1;

        options = new CliOptions(seed, turns, null, false, scenario);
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
                        error = $"invalid --scenario value '{scenarioText}': expected 'sprint1' or 'sprint2'";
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

        options = new CliOptions(seed, turns, dataDirectory, showHelp, scenario);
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

    public static bool TryResolve(string? explicitDirectory, CliScenario scenario, out string dataDirectory, out string error)
    {
        string cardsFileName = scenario == CliScenario.Sprint2 ? Sprint2CardsFileName : CardsFileName;
        string enemiesFileName = scenario == CliScenario.Sprint2 ? Sprint2EnemiesFileName : EnemiesFileName;

        if (!string.IsNullOrWhiteSpace(explicitDirectory))
        {
            string fullPath = Path.GetFullPath(explicitDirectory);
            if (!IsDataDirectory(fullPath, cardsFileName, enemiesFileName))
            {
                dataDirectory = string.Empty;
                error = $"'{explicitDirectory}' does not contain both {cardsFileName} and {enemiesFileName}.";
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
                if (IsDataDirectory(candidate, cardsFileName, enemiesFileName))
                {
                    dataDirectory = candidate;
                    error = string.Empty;
                    return true;
                }
                current = current.Parent;
            }
        }

        dataDirectory = string.Empty;
        error = $"could not locate godot/Data containing {cardsFileName} and {enemiesFileName} from the current directory or its parents; pass --data-dir <path>.";
        return false;
    }

    private static bool IsDataDirectory(string path, string cardsFileName, string enemiesFileName)
        => Directory.Exists(path)
           && File.Exists(Path.Combine(path, cardsFileName))
           && File.Exists(Path.Combine(path, enemiesFileName));
}
