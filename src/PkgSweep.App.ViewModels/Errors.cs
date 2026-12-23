namespace PkgSweep.App.ViewModels;

/// <summary>Errors that can happen on any PC, such as a drive that was unplugged, and whose message helps the user.</summary>
internal static class Errors
{
    public static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException
        || (e is AggregateException all && all.InnerExceptions.All(IsExpected));

    public static string GetMessage(Exception e) => e is AggregateException all ? GetMessage(all.InnerExceptions[0]) : e.Message;
}
