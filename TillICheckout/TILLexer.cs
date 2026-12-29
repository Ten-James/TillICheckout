namespace TillICheckout;

public enum TokenKind
{
    LBracket, RBracket, LParen, RParen,
    Quote, Backslash, Caret, Colon, Comma, Dot, At,
    Assign, Arrow, Symbol,
    Ident, Quoted, Number,
    Error, End
}

public record Token(TokenKind Kind, string Text, int Pos, int Line, int Col)
{
    public override string ToString() => Kind == TokenKind.End ? "end of sentence" : $"'{Text}'";
}

public static class TILLexer
{
    public static List<Token> Lex(string text, int startLine = 1)
    {
        var tokens = new List<Token>();
        var line = startLine;
        var lineStart = 0;
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n')
            {
                line++;
                lineStart = ++i;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            var start = i;
            var startLineNo = line;
            var col = start - lineStart + 1;
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            TokenKind kind;

            switch (c)
            {
                case '[': kind = TokenKind.LBracket; i++; break;
                case ']': kind = TokenKind.RBracket; i++; break;
                case '(': kind = TokenKind.LParen; i++; break;
                case ')': kind = TokenKind.RParen; i++; break;
                case '\'': kind = TokenKind.Quote; i++; break;
                case '\\': kind = TokenKind.Backslash; i++; break;
                case '^': kind = TokenKind.Caret; i++; break;
                case ',': kind = TokenKind.Comma; i++; break;
                case '.': kind = TokenKind.Dot; i++; break;
                case '@': kind = TokenKind.At; i++; break;
                case ':' when next == '=': kind = TokenKind.Assign; i += 2; break;
                case ':': kind = TokenKind.Colon; i++; break;
                case '-' when next == '>': kind = TokenKind.Arrow; i += 2; break;
                case '+' or '-' or '*' or '/' or '=': kind = TokenKind.Symbol; i++; break;
                case '`':
                    var end = text.IndexOf('`', i + 1);
                    if (end <= i + 1)
                    {
                        // unterminated (or empty) quoted name: the rest may still arrive on the next line
                        tokens.Add(new Token(TokenKind.Error, text[i..], start, line, col));
                        return tokens;
                    }

                    kind = TokenKind.Quoted;
                    for (var j = i + 1; j < end; j++)
                    {
                        if (text[j] != '\n') continue;
                        line++;
                        lineStart = j + 1;
                    }

                    i = end + 1;
                    break;
                default:
                    if (char.IsDigit(c))
                    {
                        kind = TokenKind.Number;
                        while (i < text.Length && char.IsDigit(text[i])) i++;
                        if (i + 1 < text.Length && text[i] == '.' && char.IsDigit(text[i + 1]))
                        {
                            i++;
                            while (i < text.Length && char.IsDigit(text[i])) i++;
                        }
                    }
                    else if (char.IsLetter(c))
                    {
                        kind = TokenKind.Ident;
                        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    }
                    else
                    {
                        kind = TokenKind.Error;
                        i++;
                    }

                    break;
            }

            tokens.Add(new Token(kind, text[start..i], start, startLineNo, col));
        }

        return tokens;
    }
}
