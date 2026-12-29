namespace TillICheckout;

/// <summary>ANSI colors; disabled when output is redirected or NO_COLOR is set.</summary>
public static class Ansi
{
    public static bool Enabled { get; set; } =
        !Console.IsOutputRedirected && Environment.GetEnvironmentVariable("NO_COLOR") is null;

    public const string Bold = "1";
    public const string Dim = "90";
    public const string Red = "31";
    public const string Green = "32";
    public const string Yellow = "33";
    public const string Blue = "34";
    public const string Magenta = "35";
    public const string Cyan = "36";

    public static string Color(string text, string code) =>
        Enabled && text.Length > 0 && code.Length > 0 ? $"\e[{code}m{text}\e[0m" : text;
}

/// <summary>Syntax highlighting of TIL text (constructions, types, definitions and visualizations).</summary>
public static class Highlighter
{
    private const string Operator = Ansi.Magenta; // ' ^ \ @wt : , -> :=
    private const string Entity = Ansi.Green;     // trivialized objects: 'Karel '+
    private const string Number = Ansi.Cyan;      // '5 '4.0
    private const string Variable = Ansi.Yellow;  // x w t
    private const string Type = Ansi.Blue;        // Bool (Indiv Indiv)@tw *1
    private const string Bracket = Ansi.Bold;     // [ ]
    private const string Structure = Ansi.Dim;    // | ---/ of the visualization tree
    private const string Keyword = Ansi.Bold + ";" + Ansi.Magenta;

    private static readonly HashSet<string> BuiltinTypes =
        ["Bool", "Indiv", "Time", "World", "String", "Real", "Int", "Any", "List", "Tuple"];

    public static string Highlight(string text, TILContext? context = null)
    {
        if (!Ansi.Enabled) return text;

        var tokens = TILLexer.Lex(text);
        var result = new System.Text.StringBuilder();
        var pos = 0;

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Pos < pos) continue;
            result.Append(text, pos, token.Pos - pos);
            result.Append(Ansi.Color(token.Text, ColorOf(tokens, i, context)));
            pos = token.Pos + token.Text.Length;
        }

        result.Append(text, pos, text.Length - pos);
        return result.ToString();
    }

    private static string ColorOf(List<Token> tokens, int i, TILContext? context)
    {
        var token = tokens[i];
        var previous = i > 0 ? tokens[i - 1] : null;
        var next = i + 1 < tokens.Count ? tokens[i + 1] : null;
        var quoted = previous?.Kind == TokenKind.Quote;

        return token.Kind switch
        {
            TokenKind.LBracket or TokenKind.RBracket => Bracket,
            TokenKind.LParen or TokenKind.RParen => Type,
            TokenKind.Quote or TokenKind.Backslash or TokenKind.Caret or TokenKind.Colon
                or TokenKind.Comma or TokenKind.Assign or TokenKind.Arrow => Operator,
            // @tw belongs to a type, @wt is an intensional descent
            TokenKind.At => next is { Kind: TokenKind.Ident, Text: "tw" } ? Type : Operator,
            TokenKind.Ident when previous?.Kind == TokenKind.At => token.Text == "tw" ? Type : Operator,
            TokenKind.Ident when quoted => Entity,
            TokenKind.Ident when token.Text == "TypeDef" => Keyword,
            TokenKind.Ident when IsType(token.Text, context) => Type,
            TokenKind.Ident => Variable,
            TokenKind.Quoted => quoted ? Entity : Variable,
            TokenKind.Number when quoted => Number,
            TokenKind.Number when previous?.Kind == TokenKind.Caret => Operator,
            TokenKind.Number => Type, // order of a construction type: *1
            TokenKind.Symbol when quoted => Entity,
            TokenKind.Symbol when token.Text == "*" => Type,
            TokenKind.Symbol when token.Text is "-" or "/" => Structure,
            TokenKind.Error when token.Text == "|" => Structure,
            TokenKind.Error => Ansi.Red,
            _ => ""
        };
    }

    private static bool IsType(string name, TILContext? context) =>
        BuiltinTypes.Contains(name)
        || (name.StartsWith("Any") && name[3..].All(char.IsDigit))
        || context?.LookupTypeDefinition(name) is not null;
}
