using System.Text;
using System.Text.Json;

namespace WenJianLu.Core.Persistence;

/// <summary>
/// Thrown when a save file declares a <c>saveVersion</c> newer than the running build supports.
/// Callers must never silently downgrade or overwrite a newer save file.
/// </summary>
public sealed class SaveVersionTooNewException : IOException
{
    public SaveVersionTooNewException(int foundVersion, int supportedVersion)
        : base($"Save file version {foundVersion} is newer than supported version {supportedVersion}.")
    {
        FoundVersion = foundVersion;
        SupportedVersion = supportedVersion;
    }

    public int FoundVersion { get; }

    public int SupportedVersion { get; }
}

public sealed record SaveLoadOutcome<T>(T Data, bool RecoveredFromBackup);

/// <summary>
/// Crash-safe atomic JSON persistence: writes to <c>.tmp</c>, copies any existing primary file to <c>.bak</c>,
/// and atomically moves <c>.tmp</c> into place. On load, corrupted primary files fall back to <c>.bak</c>.
/// </summary>
public static class AtomicJsonStorage
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static string GetBackupPath(string path) => path + ".bak";

    public static string GetTempPath(string path) => path + ".tmp";

    public static void SaveAtomic(string path, string jsonContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(jsonContent);

        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = GetTempPath(fullPath);
        string backupPath = GetBackupPath(fullPath);

        File.WriteAllText(tempPath, jsonContent, Utf8NoBom);

        if (File.Exists(fullPath))
        {
            File.Copy(fullPath, backupPath, overwrite: true);
        }

        File.Move(tempPath, fullPath, overwrite: true);
    }

    public static SaveLoadOutcome<T> LoadWithBackupFallback<T>(string path, Func<string, T> deserializeAndValidate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(deserializeAndValidate);

        string fullPath = Path.GetFullPath(path);
        string backupPath = GetBackupPath(fullPath);
        Exception? primaryError = null;

        if (File.Exists(fullPath))
        {
            try
            {
                string raw = File.ReadAllText(fullPath, Utf8NoBom);
                T data = deserializeAndValidate(raw);
                return new SaveLoadOutcome<T>(data, RecoveredFromBackup: false);
            }
            catch (SaveVersionTooNewException)
            {
                throw;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or IOException)
            {
                primaryError = ex;
            }
        }

        if (File.Exists(backupPath))
        {
            try
            {
                string backupRaw = File.ReadAllText(backupPath, Utf8NoBom);
                T backupData = deserializeAndValidate(backupRaw);
                return new SaveLoadOutcome<T>(backupData, RecoveredFromBackup: true);
            }
            catch (SaveVersionTooNewException)
            {
                throw;
            }
            catch (Exception backupEx)
            {
                throw new InvalidDataException(
                    $"Failed to load save '{fullPath}' and its backup '{backupPath}'.",
                    backupEx);
            }
        }

        if (primaryError is not null)
        {
            throw new InvalidDataException($"Save file '{fullPath}' is corrupted and no backup exists.", primaryError);
        }

        throw new FileNotFoundException($"Save file '{fullPath}' does not exist.", fullPath);
    }

    public static void DeleteWithBackups(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string fullPath = Path.GetFullPath(path);
        TryDelete(fullPath);
        TryDelete(GetBackupPath(fullPath));
        TryDelete(GetTempPath(fullPath));
    }

    private static void TryDelete(string filePath)
    {
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
    }
}
