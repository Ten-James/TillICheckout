using System.Text.RegularExpressions;
using TillICheckout.Nodes;

namespace TillICheckout;

class Program
{
    static int Main(string[] args)
    {
        if (args.Length > 0 && !File.Exists(args[0]))
        {
            Console.Error.WriteLine($"file '{args[0]}' not found");
            return 1;
        }

        using var input = args.Length > 0 ? new StreamReader(args[0]) : Console.In;
        var interactive = args.Length == 0 && !Console.IsInputRedirected;

        var context = new TILContext();
        var buffer = "";
        var bufferLine = 1;

        while (true)
        {
            if (interactive) Console.Write(string.IsNullOrWhiteSpace(buffer) ? "til> " : "...> ");
            var line = input.ReadLine();
            if (line is null) break;

            buffer += line + "\n";
            (buffer, bufferLine) = RunCompleteSentences(context, buffer, bufferLine);
        }

        var rest = TILLexer.Lex(buffer, bufferLine);
        if (rest.Count > 0)
            Console.WriteLine($"{LinePrefix(rest[0].Line)} {Error("error:")} missing '.' at the end of '{Collapse(buffer)}'");

        return 0;
    }

    /// <summary>Runs every sentence terminated by '.' and returns the unfinished rest of the buffer.</summary>
    private static (string Buffer, int Line) RunCompleteSentences(TILContext context, string buffer, int bufferLine)
    {
        var tokens = TILLexer.Lex(buffer, bufferLine);
        var lastDot = tokens.FindLastIndex(t => t.Kind == TokenKind.Dot);
        if (lastDot < 0) return (buffer, bufferLine);

        var start = 0;
        for (var i = 0; i <= lastDot; i++)
        {
            if (tokens[i].Kind != TokenKind.Dot) continue;
            var sentence = tokens.GetRange(start, i - start);
            if (sentence.Count > 0)
                RunSentence(context, sentence, buffer[sentence[0].Pos..tokens[i].Pos]);
            start = i + 1;
        }

        var dot = tokens[lastDot];
        return (buffer[(dot.Pos + 1)..], dot.Line);
    }

    private static void RunSentence(TILContext context, List<Token> tokens, string source)
    {
        var line = tokens[0].Line;
        var text = Collapse(source) + ".";
        try
        {
            var sentence = TILParser.ParseSentence(tokens, context);
            var output = context.Run(sentence);
            if (sentence is ConstructionSentence)
            {
                Console.WriteLine($"{LinePrefix(line)} {Highlighter.Highlight(text, context)}");
                Console.WriteLine(output);
                Console.WriteLine();
            }
            else
            {
                Console.WriteLine($"{LinePrefix(line)} {output}");
            }
        }
        catch (TILException e)
        {
            var where = e.Column is { } col ? $"{e.Line}:{col}" : $"{e.Line ?? line}";
            Console.WriteLine($"{LinePrefix(where)} {Error("error:")} {e.Message}");
            Console.WriteLine($"    {Ansi.Color("in:", Ansi.Dim)} {Highlighter.Highlight(text, context)}");
            Console.WriteLine();
        }
        catch (Exception e)
        {
            Console.WriteLine($"{LinePrefix(line)} {Error("internal error:")} {e.Message}");
            Console.WriteLine($"    {Ansi.Color("in:", Ansi.Dim)} {Highlighter.Highlight(text, context)}");
            Console.WriteLine();
        }
    }

    private static string LinePrefix(object line) => Ansi.Color($"line {line}:", Ansi.Dim);

    private static string Error(string text) => Ansi.Color(text, Ansi.Bold + ";" + Ansi.Red);

    private static string Collapse(string source) => Regex.Replace(source.Trim(), @"\s+", " ");
}
