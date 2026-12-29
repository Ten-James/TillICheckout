namespace TillICheckout;

public enum TILTypeEnum
{
    Bool,
    Individual,
    Time,
    World,
    String,
    Real,
    Int,
    Any,
    Construction,
    Function,
    List,
    Tuple
}

public class TILTypeMetadata
{
}

public class TillTypeFunctionMetadata : TILTypeMetadata
{
    public required TILType Result;
    public required TILType[] Args;
}

public class TillTypeConstructionMetadata : TILTypeMetadata
{
    /// <summary>Type of the object the construction v-constructs; null when unknown (plain <c>*</c>).</summary>
    public TILType? ToTrivialization;

    /// <summary>Order n of the construction (*n) when known from the construction itself (Def. 2.5);
    /// otherwise it is derived from the constructed type.</summary>
    public int? ConstructionOrder;
}

/// <summary>Type variable: <c>Any</c> is a wildcard, <c>Any1</c>, <c>Any2</c>, ... are bound per composition.</summary>
public class TillTypeAnyMetadata : TILTypeMetadata
{
    public required string Name;
}

public class TillTypeElementMetadata : TILTypeMetadata
{
    public required TILType Element;
}

public record TILType(
    TILTypeEnum type,
    TILTypeMetadata metadata
)
{
    public bool IsAny => type == TILTypeEnum.Any;

    /// <summary>Order of a construction type (*1, *2, ...); 0 for non-construction types.</summary>
    public int Order => metadata switch
    {
        TillTypeConstructionMetadata c => c.ConstructionOrder ?? 1 + (c.ToTrivialization?.Order ?? 0),
        TillTypeFunctionMetadata f => f.Args.Select(a => a.Order).Append(f.Result.Order).Max(),
        TillTypeElementMetadata e => e.Element.Order,
        _ => 0
    };

    /// <summary>Matches ((T Time) World), i.e. T@tw.</summary>
    public bool IsAtTauOmega(out TILType inner)
    {
        inner = this;
        if (metadata is TillTypeFunctionMetadata outer
            && outer.Args.Length == 1 && outer.Args[0].type == TILTypeEnum.World
            && outer.Result.metadata is TillTypeFunctionMetadata tau
            && tau.Args.Length == 1 && tau.Args[0].type == TILTypeEnum.Time)
        {
            inner = tau.Result;
            return true;
        }

        return false;
    }

    public override string ToString()
    {
        if (IsAtTauOmega(out var inner))
            return $"{inner}@tw";

        return metadata switch
        {
            TillTypeAnyMetadata any => any.Name,
            TillTypeConstructionMetadata { ToTrivialization: null } => "*",
            TillTypeConstructionMetadata => $"*{Order}",
            TillTypeFunctionMetadata f => $"({f.Result} {string.Join(" ", f.Args.Select(x => x.ToString()))})",
            TillTypeElementMetadata e => $"{(type == TILTypeEnum.List ? "List" : "Tuple")}({e.Element})",
            _ => type switch
            {
                TILTypeEnum.Bool => "Bool",
                TILTypeEnum.Individual => "Indiv",
                TILTypeEnum.Time => "Time",
                TILTypeEnum.World => "World",
                TILTypeEnum.String => "String",
                TILTypeEnum.Real => "Real",
                TILTypeEnum.Int => "Int",
                _ => throw new ArgumentException()
            }
        };
    }

    public virtual bool Equals(TILType? other)
    {
        if (other is null || type != other.type) return false;
        return (metadata, other.metadata) switch
        {
            (TillTypeAnyMetadata a, TillTypeAnyMetadata b) => a.Name == b.Name,
            (TillTypeConstructionMetadata a, TillTypeConstructionMetadata b) =>
                Equals(a.ToTrivialization, b.ToTrivialization),
            (TillTypeFunctionMetadata a, TillTypeFunctionMetadata b) =>
                a.Result.Equals(b.Result) && a.Args.SequenceEqual(b.Args),
            (TillTypeElementMetadata a, TillTypeElementMetadata b) => a.Element.Equals(b.Element),
            _ => true
        };
    }

    public override int GetHashCode() => ToString().GetHashCode();

    public TILType AtTauOmega() => Function(Function(this, [Time()]), [World()]);

    public static TILType Bool() => new(TILTypeEnum.Bool, new TILTypeMetadata());
    public static TILType Individual() => new(TILTypeEnum.Individual, new TILTypeMetadata());
    public static TILType Time() => new(TILTypeEnum.Time, new TILTypeMetadata());
    public static TILType World() => new(TILTypeEnum.World, new TILTypeMetadata());
    public static TILType Str() => new(TILTypeEnum.String, new TILTypeMetadata());
    public static TILType Real() => new(TILTypeEnum.Real, new TILTypeMetadata());
    public static TILType Int() => new(TILTypeEnum.Int, new TILTypeMetadata());

    public static TILType Any(string name = "Any") =>
        new(TILTypeEnum.Any, new TillTypeAnyMetadata { Name = name });

    public static TILType Construction(TILType? of, int? order = null) =>
        new(TILTypeEnum.Construction, new TillTypeConstructionMetadata { ToTrivialization = of, ConstructionOrder = order });

    /// <summary>Order of the type in the ramified hierarchy (Def. 2.5): first-order types are 1, *n is n + 1.</summary>
    public int TypeOrder => Order + 1;

    public static TILType Function(TILType result, TILType[] args) =>
        new(TILTypeEnum.Function, new TillTypeFunctionMetadata { Result = result, Args = args });

    public static TILType List(TILType element) =>
        new(TILTypeEnum.List, new TillTypeElementMetadata { Element = element });

    public static TILType Tuple(TILType element) =>
        new(TILTypeEnum.Tuple, new TillTypeElementMetadata { Element = element });
}
