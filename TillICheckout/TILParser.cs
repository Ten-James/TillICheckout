using System.Text.RegularExpressions;
using TillICheckout.Nodes;

namespace TillICheckout;

/// <summary>
/// Recursive-descent parser for tsgrammar-ebnf-v5.1. Works on the tokens of one sentence
/// (everything before the terminating '.').
/// </summary>
public partial class TILParser
{
    private readonly List<Token> tokens;
    private readonly TILContext context;
    private readonly Token end;
    private int pos;

    private TILParser(List<Token> tokens, TILContext context)
    {
        this.tokens = tokens;
        this.context = context;
        var last = tokens.LastOrDefault();
        end = last is null
            ? new Token(TokenKind.End, "", 0, 1, 1)
            : new Token(TokenKind.End, "", last.Pos + last.Text.Length, last.Line, last.Col + last.Text.Length);
    }

    public static Sentence ParseSentence(List<Token> tokens, TILContext context)
    {
        var parser = new TILParser(tokens, context);
        var sentence = parser.ParseSentence();
        parser.ExpectEnd();
        return sentence;
    }

    public static TILType ParseType(string text, TILContext context)
    {
        var parser = new TILParser(TILLexer.Lex(text), context);
        var type = parser.ParseDataType();
        parser.ExpectEnd();
        return type;
    }

    #region helpers

    private Token Current => Peek(0);
    private Token Peek(int offset) => pos + offset < tokens.Count ? tokens[pos + offset] : end;

    private Token Next()
    {
        var token = Current;
        if (pos < tokens.Count) pos++;
        return token;
    }

    private bool Is(TokenKind kind, string? text = null) =>
        Current.Kind == kind && (text is null || Current.Text == text);

    private static bool IsUpperIdent(Token t) => t.Kind == TokenKind.Ident && char.IsUpper(t.Text[0]);
    private static bool IsLowerIdent(Token t) => t.Kind == TokenKind.Ident && char.IsLower(t.Text[0]);

    private static bool IsEntityToken(Token t) =>
        IsUpperIdent(t) || t.Kind is TokenKind.Quoted or TokenKind.Number or TokenKind.Symbol;

    private Token Expect(TokenKind kind, string description)
    {
        if (Current.Kind != kind) throw Error($"expected {description}, found {Current}");
        return Next();
    }

    private void ExpectEnd()
    {
        if (Current.Kind != TokenKind.End) throw Error($"unexpected {Current}, expected '.'");
    }

    private TILException Error(string message)
    {
        var at = Current;
        if (at.Kind == TokenKind.Error)
            message = at.Text.StartsWith('`') ? "unterminated quoted name" : $"invalid character '{at.Text}'";
        return new TILException(message, at.Line, at.Col);
    }

    #endregion

    #region sentences

    // sentence content = type definition | entity definition | construction | global variable definition
    private Sentence ParseSentence()
    {
        if (Is(TokenKind.Ident, "TypeDef") && Peek(1).Kind == TokenKind.Ident)
            return ParseTypeDefinition();

        var second = Peek(1);
        if ((IsUpperIdent(Current) || Is(TokenKind.Quoted)) &&
            (second.Kind == TokenKind.Comma || second is { Kind: TokenKind.Symbol, Text: "/" }))
            return ParseEntityDefinition();

        if (IsLowerIdent(Current) && second.Kind is TokenKind.Comma or TokenKind.Arrow)
            return ParseGlobalVariableDefinition();

        return new ConstructionSentence(ParseConstruction());
    }

    // type definition = "TypeDef", type name, ":=", data type
    private Sentence ParseTypeDefinition()
    {
        Next();
        if (!IsUpperIdent(Current)) throw Error($"expected type name, found {Current}");
        var name = Next().Text;
        Expect(TokenKind.Assign, "':='");
        return new TypeDefinition(name, ParseDataType());
    }

    // entity definition = entity name, {",", entity name}, "/", data type
    private Sentence ParseEntityDefinition()
    {
        var names = new List<string> { ParseEntityName() };
        while (Is(TokenKind.Comma))
        {
            Next();
            names.Add(ParseEntityName());
        }

        if (!Is(TokenKind.Symbol, "/")) throw Error($"expected '/', found {Current}");
        Next();
        return new EntityDefinition(names, ParseDataType());
    }

    private string ParseEntityName()
    {
        if (!IsUpperIdent(Current) && !Is(TokenKind.Quoted))
            throw Error($"expected entity name, found {Current}");
        return Next().Text;
    }

    // global variable definition = variable name, {",", variable name}, "->", data type
    private Sentence ParseGlobalVariableDefinition()
    {
        var names = new List<string> { ParseVariableName() };
        while (Is(TokenKind.Comma))
        {
            Next();
            names.Add(ParseVariableName());
        }

        Expect(TokenKind.Arrow, "'->'");
        return new GlobalVariableDefinition(names, ParseDataType());
    }

    private string ParseVariableName()
    {
        if (!IsLowerIdent(Current)) throw Error($"expected variable name, found {Current}");
        return Next().Text;
    }

    #endregion

    #region constructions

    [GeneratedRegex("^(w[0-9_]*)(t[0-9_]*)$")]
    private static partial Regex WorldTimeRegex();

    // construction = (trivialisation | variable | closure | n-execution | composition), ["@wt"]
    private IExpr ParseConstruction()
    {
        var expr = ParsePrimary();
        while (Is(TokenKind.At))
        {
            Next();
            var suffix = Current;
            var match = suffix.Kind == TokenKind.Ident ? WorldTimeRegex().Match(suffix.Text) : Match.Empty;
            if (!match.Success) throw Error($"expected '@wt', found '@{suffix.Text}'");
            Next();
            expr = new IntensionalDescent(expr, match.Groups[1].Value, match.Groups[2].Value);
        }

        return expr;
    }

    private IExpr ParsePrimary()
    {
        var token = Current;
        switch (token.Kind)
        {
            case TokenKind.Quote:
                Next();
                return new Trivialization(ParseConstructionOrEntity());
            case TokenKind.Caret:
                Next();
                var order = Current;
                if (order.Kind != TokenKind.Number || order.Text.Length != 1 || order.Text == "0")
                    throw Error($"expected nonzero digit after '^', found {order}");
                Next();
                return new Execution(order.Text[0] - '0', ParseConstructionOrEntity());
            case TokenKind.LBracket:
                Next();
                return Is(TokenKind.Backslash) ? ParseClosure() : ParseComposition();
            case TokenKind.Ident when IsLowerIdent(token):
                Next();
                return new Variable(token.Text);
            case var _ when IsEntityToken(token):
                throw Error($"entity {token} must be trivialised ('{token.Text})");
            default:
                throw Error($"expected construction, found {token}");
        }
    }

    // trivialisation / n-execution operand: construction | entity
    private IExpr ParseConstructionOrEntity()
    {
        var token = Current;
        if (!IsEntityToken(token)) return ParsePrimary();
        Next();
        return new Entity(token.Text, token.Kind == TokenKind.Number);
    }

    // composition = "[", construction, construction, {construction}, "]"
    private IExpr ParseComposition()
    {
        var items = new List<IExpr>();
        while (!Is(TokenKind.RBracket))
        {
            if (Is(TokenKind.End)) throw Error("missing ']'");
            items.Add(ParseConstruction());
        }

        Next();
        if (items.Count < 2) throw Error("composition needs a function and at least one argument");
        return new Composition(items[0], items[1..].ToArray());
    }

    // closure = "[", "\", typed variables, construction, "]"
    private IExpr ParseClosure()
    {
        Next();
        var variables = new List<TypedVariable> { ParseTypedVariable() };
        while (Is(TokenKind.Comma))
        {
            Next();
            variables.Add(ParseTypedVariable());
        }

        var body = ParseConstruction();
        Expect(TokenKind.RBracket, "']'");
        return new Closure(variables, body);
    }

    // typed variable = variable name, [":", data type]
    private TypedVariable ParseTypedVariable()
    {
        var name = ParseVariableName();
        if (!Is(TokenKind.Colon)) return new TypedVariable(name, null);
        Next();
        return new TypedVariable(name, ParseDataType());
    }

    #endregion

    #region types

    [GeneratedRegex("^Any[0-9]*$")]
    private static partial Regex AnyRegex();

    // data type = (embeded type | list type | touple type | user type | enclosed data type), ["@tw"]
    private TILType ParseDataType()
    {
        var token = Current;
        TILType type;
        switch (token.Kind)
        {
            case TokenKind.Ident:
                Next();
                type = token.Text switch
                {
                    "Bool" => TILType.Bool(),
                    "Indiv" => TILType.Individual(),
                    "Time" => TILType.Time(),
                    "String" => TILType.Str(),
                    "World" => TILType.World(),
                    "Real" => TILType.Real(),
                    "Int" => TILType.Int(),
                    _ when AnyRegex().IsMatch(token.Text) => TILType.Any(token.Text),
                    "List" or "Tuple" when Is(TokenKind.LParen) => ParseElementType(token.Text),
                    _ when char.IsUpper(token.Text[0]) => context.LookupTypeDefinition(token.Text)
                                                          ?? throw new TILException($"unknown type '{token.Text}'", token.Line, token.Col),
                    _ => throw new TILException($"expected data type, found {token}", token.Line, token.Col)
                };
                break;
            case TokenKind.Symbol when token.Text == "*":
                Next();
                type = TILType.Construction(null);
                break;
            case TokenKind.LParen:
                Next();
                var parts = new List<TILType> { ParseDataType() };
                while (!Is(TokenKind.RParen))
                {
                    if (Is(TokenKind.End)) throw Error("missing ')'");
                    parts.Add(ParseDataType());
                }

                Next();
                type = parts.Count == 1 ? parts[0] : TILType.Function(parts[0], parts[1..].ToArray());
                break;
            default:
                throw Error($"expected data type, found {token}");
        }

        while (Is(TokenKind.At))
        {
            Next();
            if (!Is(TokenKind.Ident, "tw")) throw Error($"expected '@tw', found '@{Current.Text}'");
            Next();
            type = type.AtTauOmega();
        }

        return type;
    }

    private TILType ParseElementType(string kind)
    {
        Expect(TokenKind.LParen, "'('");
        var element = ParseDataType();
        Expect(TokenKind.RParen, "')'");
        return kind == "List" ? TILType.List(element) : TILType.Tuple(element);
    }

    #endregion
}
