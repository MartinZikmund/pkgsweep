using System.Text.Json;
using System.Text.Json.Serialization;

namespace PkgSweep.Core.Scheduling;

/// <param name="WhenFreeBelow">Clean only when a drive with a cache has less free space than this, in bytes.</param>
public sealed record ScheduleSettings(Frequency Frequency, long? WhenFreeBelow)
{
    private const int CurrentVersion = 1;

    /// <summary>Returns null when nothing is scheduled.</summary>
    public static ScheduleSettings? Load(string file)
    {
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(file), ScheduleSettingsJson.Default.SavedSchedule) is { Version: CurrentVersion } saved
                ? new(saved.Frequency, saved.WhenFreeBelow)
                : throw new InvalidDataException($"The schedule {file} is empty or was written by a newer pkgsweep.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"The schedule {file} is damaged. Run 'pkgsweep schedule weekly' or 'pkgsweep schedule off' to replace it.", e);
        }
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new(CurrentVersion, Frequency, WhenFreeBelow), ScheduleSettingsJson.Default.SavedSchedule));
        File.Move(temporary, file, overwrite: true);
    }
}

internal sealed record SavedSchedule(int Version, Frequency Frequency, long? WhenFreeBelow = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, RespectRequiredConstructorParameters = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SavedSchedule))]
internal sealed partial class ScheduleSettingsJson : JsonSerializerContext;
