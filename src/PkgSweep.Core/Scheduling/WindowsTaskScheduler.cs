using System.Text;
using System.Xml.Linq;

namespace PkgSweep.Core.Scheduling;

public sealed class WindowsTaskScheduler(ProcessRunner run) : IScheduler
{
    private const string TaskName = "pkgsweep";
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private static readonly string[] Months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    public string Name => "Task Scheduler";

    public void Install(Frequency frequency, ScheduledCommand command)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, CreateTask(frequency, command).ToString(), Encoding.Unicode);
            run.RunOrThrow("schtasks", "/Create", "/TN", TaskName, "/F", "/XML", file);
        }
        finally
        {
            File.Delete(file);
        }
    }

    public void Remove()
    {
        if (IsInstalled())
        {
            run.RunOrThrow("schtasks", "/Delete", "/TN", TaskName, "/F");
        }
    }

    public bool IsInstalled() => run("schtasks", "/Query", "/TN", TaskName).ExitCode == 0;

    private static XElement CreateTask(Frequency frequency, ScheduledCommand command) => new(
        Ns + "Task",
        new XAttribute("version", "1.2"),
        Element("RegistrationInfo", Element("Description", "Cleans package caches with pkgsweep.")),
        Element("Triggers", Element("CalendarTrigger", Element("StartBoundary", "2026-01-01T12:00:00"), CreateInterval(frequency))),
        Element("Principals", Element("Principal", Element("LogonType", "InteractiveToken"), Element("RunLevel", "LeastPrivilege"))),
        Element(
            "Settings",
            Element("MultipleInstancesPolicy", "IgnoreNew"),
            Element("DisallowStartIfOnBatteries", "false"),
            Element("StopIfGoingOnBatteries", "false"),
            Element("StartWhenAvailable", "true"),
            Element("ExecutionTimeLimit", "PT4H")),
        Element(
            "Actions",
            Element(
                "Exec",

                // Without this, a console window would pop up during each cleanup.
                Element("Command", Path.Combine(Environment.SystemDirectory, "conhost.exe")),
                Element("Arguments", $"--headless \"{command.Executable}\" {string.Join(' ', command.Arguments)}"))));

    private static XElement CreateInterval(Frequency frequency) => frequency switch
    {
        Frequency.Daily => Element("ScheduleByDay", Element("DaysInterval", "1")),
        Frequency.Weekly => Element("ScheduleByWeek", Element("WeeksInterval", "1"), Element("DaysOfWeek", Element("Monday"))),
        _ => Element("ScheduleByMonth", Element("DaysOfMonth", Element("Day", "1")), Element("Months", [.. Months.Select(m => Element(m))])),
    };

    private static XElement Element(string name, params object[] content) => new(Ns + name, content);
}
