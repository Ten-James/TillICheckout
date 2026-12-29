using System.Collections.Immutable;

namespace TillICheckout.Nodes;

/// <summary>Context in which a constituent occurs; a higher context dominates a lower one.</summary>
public enum Supposition
{
    Extensional,
    Intensional,
    Hyperintensional
}

/// <summary>
/// Where an occurrence sits inside the classified construction
/// (Duží, TIL jako procedurální logika, ch. 11, Def. 11.2 and 11.5–11.8).
/// </summary>
/// <param name="Mentioned">Displayed by a Trivialization that is not cancelled by ^2 (Def. 11.2): hyperintensional.</param>
/// <param name="FunctionPosition">The occurrence is X of a Composition [X Y1..Ym]: extensional supposition (Def. 11.5 iii.2).</param>
/// <param name="Pending">How many Compositions will apply the function this occurrence constructs.</param>
/// <param name="Generic">Number of enclosing λ-closures not applied to an argument: generic context (Def. 11.6).</param>
/// <param name="Substituted">Variables replaced by an enclosing ^2[Sub ...]; they are not constituents of the result.</param>
public record Position(
    bool Mentioned = false,
    bool FunctionPosition = false,
    int Pending = 0,
    int Generic = 0,
    ImmutableHashSet<string>? Substituted = null)
{
    public ImmutableHashSet<string> SubstitutedVariables => Substituted ?? ImmutableHashSet<string>.Empty;

    /// <summary>Position of an argument Yi of a Composition: not applied, not in function position.</summary>
    public Position Argument() => this with { FunctionPosition = false, Pending = 0 };

    /// <summary>Position of X in a Composition [X Y1..Ym] (or of C in C@wt, applied <paramref name="applications"/> times).</summary>
    public Position Function(int applications = 1) =>
        this with { FunctionPosition = true, Pending = Pending + applications };

    public Position Mention() => this with { Mentioned = true };
}

/// <summary>
/// Collects the constituents of a construction by the context they occur in.
///  - hyperintensional: mentioned, i.e. inside a Trivialization not cancelled by a Double Execution (Def. 11.2);
///  - intensional: occurs with intensional supposition, i.e. it is not in the function position of a Composition
///    (Def. 11.5), or it occurs in a generic context, i.e. inside a λ-closure that is not applied (Def. 11.6, 11.7);
///  - extensional: everything else (Def. 11.7).
/// The leading λw λt of the whole construction is ignored (Def. 11.8): its constituents occur as in its body.
/// </summary>
public class Occurrences
{
    private readonly Dictionary<Supposition, List<string>> terms = new()
    {
        [Supposition.Extensional] = [],
        [Supposition.Intensional] = [],
        [Supposition.Hyperintensional] = []
    };

    public void Add(Supposition supposition, string term)
    {
        var list = terms[supposition];
        if (!list.Contains(term)) list.Add(term);
    }

    /// <summary>Records an occurrence at <paramref name="position"/>.</summary>
    public void Add(Position position, string term) => Add(Of(position), term);

    public void Add(Position position, IExpr expr) => Add(position, expr.ToString());

    /// <summary>Def. 11.7: intensional iff intensional supposition (not in function position, Def. 11.5)
    /// or generic context.</summary>
    public static Supposition Of(Position position) =>
        position.Mentioned ? Supposition.Hyperintensional
        : !position.FunctionPosition || position.Generic > 0 ? Supposition.Intensional
        : Supposition.Extensional;

    public override string ToString() => Format(null);

    /// <summary>One line per context, terms comma separated and syntax highlighted.</summary>
    public string Format(TILContext? context) =>
        Line("intensional:      ", Supposition.Intensional, Ansi.Yellow, context) + "\n" +
        Line("extensional:      ", Supposition.Extensional, Ansi.Green, context) + "\n" +
        Line("hyperintensional: ", Supposition.Hyperintensional, Ansi.Magenta, context);

    private string Line(string label, Supposition supposition, string color, TILContext? context) =>
        Ansi.Color(label, Ansi.Bold + ";" + color) +
        string.Join(Ansi.Color(", ", Ansi.Dim), terms[supposition].Select(t => Highlighter.Highlight(t, context)));
}
