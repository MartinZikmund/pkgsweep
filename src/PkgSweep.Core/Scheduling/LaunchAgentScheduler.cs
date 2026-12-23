using System.Xml.Linq;

namespace PkgSweep.Core.Scheduling;

/// <summary>macOS. A missed run is caught up when the Mac wakes up, but not when it was turned off.</summary>
public sealed class LaunchAgentScheduler(ProcessRunner run, string agentsFolder) : IScheduler
{
    private const string Label = "io.github.martinzikmund.pkgsweep";

    private readonly string _file = Path.Combine(agentsFolder, $"{Label}.plist");

    public string Name => "launchd";

    public void Install(Frequency frequency, ScheduledCommand command)
    {
        Remove();
        Directory.CreateDirectory(agentsFolder);
        CreateAgent(frequency, command).Save(_file);
        try
        {
            run.RunOrThrow("launchctl", "bootstrap", GetDomain(), _file);
        }
        catch (IOException)
        {
            // Otherwise macOS would load it at the next login.
            File.Delete(_file);
            throw;
        }
    }

    public void Remove()
    {
        if (!File.Exists(_file))
        {
            return;
        }

        // Fails when the agent isn't loaded, which is fine.
        run("launchctl", "bootout", $"{GetDomain()}/{Label}");
        File.Delete(_file);
    }

    public bool IsInstalled() => File.Exists(_file) && run("launchctl", "print", $"{GetDomain()}/{Label}").ExitCode == 0;

    private string GetDomain() => $"gui/{run.RunOrThrow("id", "-u").Output.Trim()}";

    private static XDocument CreateAgent(Frequency frequency, ScheduledCommand command) => new(
        new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN", "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null),
        new XElement(
            "plist",
            new XAttribute("version", "1.0"),
            new XElement(
                "dict",
                Key("Label"),
                new XElement("string", Label),
                Key("ProgramArguments"),
                new XElement("array", new XElement("string", command.Executable), command.Arguments.Select(a => new XElement("string", a))),
                Key("ProcessType"),
                new XElement("string", "Background"),
                Key("LowPriorityIO"),
                new XElement("true"),
                Key("StartCalendarInterval"),
                new XElement("dict", Number("Hour", 12), Number("Minute", 0), GetDay(frequency)))));

    private static object[] GetDay(Frequency frequency) => frequency switch
    {
        Frequency.Daily => [],
        Frequency.Weekly => Number("Weekday", 1),
        _ => Number("Day", 1),
    };

    private static XElement Key(string name) => new("key", name);

    private static object[] Number(string name, int value) => [Key(name), new XElement("integer", value)];
}
