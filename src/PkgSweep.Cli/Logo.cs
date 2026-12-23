namespace PkgSweep.Cli;

public static class Logo
{
    private const string Art = """
                      __
                     / /
                    / /                  _
               ____/ /_            _ __ | | ____ _ _____      _____  ___ _ __
              /_______/           | '_ \| |/ / _` / __\ \ /\ / / _ \/ _ \ '_ \
             / / / / |   ____     | |_) |   < (_| \__ \\ V  V /  __/  __/ |_) |
            / / / / /|  |_[]_|    | .__/|_|\_\__, |___/ \_/\_/ \___|\___| .__/
           / / / / / |  |    |    |_|        |___/                      |_|
          /_/_/_/_/__|  |____|
        """;

    /// <summary>One letter for each character of the art: collar, bristles and box. The rest has the normal color.</summary>
    private const string Colors = """



               cccc   c
              ccccccccc
             b b b b b   xxxx
            b b b b bb  xx  xx
           b b b b b b  x    x
          bbbbbbbbbbbb  xxxxxx
        """;

    private static readonly string[] ArtLines = Art.ReplaceLineEndings("\n").Split('\n');
    private static readonly string[] ColorLines = Colors.ReplaceLineEndings("\n").Split('\n');

    public static int Width => ArtLines.Max(line => line.Length);

    public static void Write(TextWriter output, Action<ConsoleColor?> setColor)
    {
        foreach (var (art, colors) in ArtLines.Zip(ColorLines))
        {
            ConsoleColor? current = null;
            for (var i = 0; i < art.Length; i++)
            {
                var color = i < colors.Length ? GetColor(colors[i]) : null;
                if (color != current)
                {
                    setColor(color);
                    current = color;
                }

                output.Write(art[i]);
            }

            setColor(null);
            output.WriteLine();
        }

        output.WriteLine();
    }

    private static ConsoleColor? GetColor(char letter) => letter switch
    {
        'c' => ConsoleColor.Red,
        'b' => ConsoleColor.DarkYellow,
        'x' => ConsoleColor.DarkCyan,
        _ => null,
    };
}
