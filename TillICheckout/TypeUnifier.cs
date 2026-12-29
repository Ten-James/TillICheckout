namespace TillICheckout;

/// <summary>
/// Matches declared (expected) parameter types against argument types.
/// Numbered type variables (Any1, Any2, ...) on the expected side are bound per composition,
/// plain Any is a wildcard, and Int is accepted where Real is expected.
/// </summary>
public class TypeUnifier
{
    private readonly Dictionary<string, TILType> bindings = new();

    public bool Unify(TILType expected, TILType actual)
    {
        if (actual.IsAny) return true;

        if (expected.metadata is TillTypeAnyMetadata any)
        {
            if (any.Name == "Any") return true;
            if (!bindings.TryGetValue(any.Name, out var bound))
            {
                bindings[any.Name] = actual;
                return true;
            }

            // widen Int to Real, e.g. ['+ '5 '4.0]
            if (bound.type == TILTypeEnum.Int && actual.type == TILTypeEnum.Real)
            {
                bindings[any.Name] = actual;
                return true;
            }

            return Unify(bound, actual);
        }

        if (expected.type == TILTypeEnum.Real && actual.type == TILTypeEnum.Int) return true;
        if (expected.type != actual.type) return false;

        return (expected.metadata, actual.metadata) switch
        {
            (TillTypeConstructionMetadata e, TillTypeConstructionMetadata a) =>
                e.ToTrivialization is null || a.ToTrivialization is null ||
                Unify(e.ToTrivialization, a.ToTrivialization),
            (TillTypeFunctionMetadata e, TillTypeFunctionMetadata a) =>
                e.Args.Length == a.Args.Length && Unify(e.Result, a.Result) &&
                e.Args.Zip(a.Args).All(p => Unify(p.First, p.Second)),
            (TillTypeElementMetadata e, TillTypeElementMetadata a) => Unify(e.Element, a.Element),
            _ => true
        };
    }

    public TILType Apply(TILType type) => type.metadata switch
    {
        TillTypeAnyMetadata any => bindings.GetValueOrDefault(any.Name, type),
        TillTypeConstructionMetadata { ToTrivialization: { } inner } c => TILType.Construction(Apply(inner), c.ConstructionOrder),
        TillTypeFunctionMetadata f => TILType.Function(Apply(f.Result), f.Args.Select(Apply).ToArray()),
        TillTypeElementMetadata e => new TILType(type.type, new TillTypeElementMetadata { Element = Apply(e.Element) }),
        _ => type
    };
}
