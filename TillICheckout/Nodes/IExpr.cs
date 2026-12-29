namespace TillICheckout.Nodes;

public interface IExpr
{
    public string ToString();

    public string DebugString();

    public TILType GetType(TILContext context);

    /// <summary>Order n of the construction, i.e. it belongs to *n (Def. 2.5).</summary>
    public int Order(TILContext context);

    public string Visualize(TILContext context);

    /// <summary>Records this construction and its constituents under the context they occur in.</summary>
    public void Classify(TILContext context, Position position, Occurrences occurrences);
}

internal static class Viz
{
    public static string Leaf(string text, TILType type) => $"{text}\n|\n{type}";

    /// <summary>Appends "|label" and the resulting type under the last row of the box.</summary>
    public static string Step(StringUtils.StringBox box, string label, TILType type)
    {
        var last = box[^1];
        var pad = new string(' ', last.Length - last.TrimStart().Length);
        box.AddRow(pad + label);
        box.AddRow(pad + type);
        return box.String();
    }

    public static StringUtils.StringBox Rows(IEnumerable<string> rows) => new(string.Join("\n", rows));

    /// <summary>Type checks an application of a function type to arguments.</summary>
    public static TILType Apply(string whole, string function, TILType functionType,
        IReadOnlyList<(string Text, TILType Type)> arguments)
    {
        if (functionType.IsAny) return functionType;

        if (functionType.metadata is not TillTypeFunctionMetadata metadata)
            throw new TILException($"in {whole}: '{function}' v-constructs {functionType}, which is not a function");

        if (metadata.Args.Length != arguments.Count)
            throw new TILException(
                $"in {whole}: '{function}' of type {functionType} takes {metadata.Args.Length} argument(s), got {arguments.Count}");

        var unifier = new TypeUnifier();
        for (var i = 0; i < arguments.Count; i++)
        {
            if (!unifier.Unify(metadata.Args[i], arguments[i].Type))
                throw new TILException(
                    $"in {whole}: argument '{arguments[i].Text}' v-constructs {arguments[i].Type}, but '{function}' expects {unifier.Apply(metadata.Args[i])}");
        }

        return unifier.Apply(metadata.Result);
    }
}

public class Variable(
    string name
) : IExpr
{
    public string Name => name;

    public TILType GetType(TILContext context) => context.VariableType(name);

    /// <summary>Def. 2.5 Cn (i): a variable ranging over a type of order n is of order n.</summary>
    public int Order(TILContext context) => GetType(context).TypeOrder;

    public override string ToString() => name;

    public string DebugString() => $"Variable {name}";

    public string Visualize(TILContext context) => Viz.Leaf(name, GetType(context));

    public void Classify(TILContext context, Position position, Occurrences occurrences)
    {
        // replaced by ^2[Sub ...]: not a constituent of the executed result
        if (!position.Mentioned && position.SubstitutedVariables.Contains(name)) return;
        occurrences.Add(position, this);
    }
}

/// <summary>Non-construction object (entity, keyword, number, symbol); appears only after ' or ^n.</summary>
public class Entity(
    string name,
    bool isNumber
) : IExpr
{
    public string Name => name;

    public TILType GetType(TILContext context) =>
        isNumber
            ? name.Contains('.') ? TILType.Real() : TILType.Int()
            : context.EntityType(name);

    /// <summary>Not a construction: the order of its type, used by 'X, ^1X, ^2X (Def. 2.5 Cn ii).</summary>
    public int Order(TILContext context) => GetType(context).TypeOrder;

    public override string ToString() => name;

    public string DebugString() => $"Entity {name}";

    public string Visualize(TILContext context) => Viz.Leaf(name, GetType(context));

    /// <summary>Not a construction, so it occurs in no context.</summary>
    public void Classify(TILContext context, Position position, Occurrences occurrences)
    {
    }
}

public class Trivialization(
    IExpr expr
) : IExpr
{
    public IExpr Inner => expr;

    public TILType GetType(TILContext context) =>
        expr is Entity
            ? expr.GetType(context)
            : TILType.Construction(expr.GetType(context), expr.Order(context));

    /// <summary>Def. 2.5 Cn (ii): 'X is of the order of the type X belongs to; a construction of order k is in *k,
    /// a type of order k + 1.</summary>
    public int Order(TILContext context) => OrderOfOperand(expr, context);

    public static int OrderOfOperand(IExpr operand, TILContext context) =>
        operand is Entity ? operand.Order(context) : operand.Order(context) + 1;

    public override string ToString() => $"'{expr}";

    public string DebugString()
    {
        var cnt = expr.DebugString();
        return $"Trivialization\n  {cnt.Replace("\n", "\n  ")}";
    }

    public string Visualize(TILContext context) => Viz.Leaf(ToString(), GetType(context));

    /// <summary>Atomic: occurs with intensional supposition unless in function position;
    /// the displayed construction is mentioned (Def. 11.2).</summary>
    public void Classify(TILContext context, Position position, Occurrences occurrences) =>
        ClassifyExecuted(context, position, occurrences, 0, position);

    /// <summary>
    /// Classifies 'C executed <paramref name="levels"/> more times: each execution cancels one display,
    /// ^2'C = C, so C is used at <paramref name="used"/> (Def. 11.2 v).
    /// </summary>
    public void ClassifyExecuted(TILContext context, Position position, Occurrences occurrences, int levels, Position used)
    {
        occurrences.Add(position, this);
        if (expr is Entity) return;

        if (position.Mentioned || levels <= 0)
            expr.Classify(context, position.Mention(), occurrences);
        else if (expr is Trivialization inner)
            inner.ClassifyExecuted(context, used, occurrences, levels - 1, used);
        else
            expr.Classify(context, used, occurrences);
    }
}

public class Execution(
    int order,
    IExpr expr
) : IExpr
{
    /// <summary>Def. 2.5 Cn (ii): like 'X, so ^1X is one order higher than X.</summary>
    public int Order(TILContext context) => Trivialization.OrderOfOperand(expr, context);

    public TILType GetType(TILContext context)
    {
        // Def. 2.4 v, vi: an object that is not a construction cannot be executed, ^nX would be improper
        if (expr is Entity)
            throw new TILException($"in {this}: '{expr}' is not a construction, so it cannot be executed (^{order}{expr} is improper)");

        var type = expr.GetType(context);
        for (var i = 1; i < order; i++)
        {
            if (type.IsAny) return type;
            if (type.metadata is not TillTypeConstructionMetadata construction)
                throw new TILException(
                    $"in {this}: '{expr}' must v-construct a construction of order {order - 1}, but v-constructs {type}");
            type = construction.ToTrivialization ?? TILType.Any();
        }

        return type;
    }

    public override string ToString() => $"^{order}{expr}";

    public string DebugString()
    {
        var cnt = expr.DebugString();
        return $"Execution {order}\n  {cnt.Replace("\n", "\n  ")}";
    }

    public string Visualize(TILContext context)
    {
        var prefix = $"^{order}";
        var inner = new StringUtils.StringBox(expr.Visualize(context));
        var box = Viz.Rows(inner.Select((row, i) => (i == 0 ? prefix : new string(' ', prefix.Length)) + row));
        return Viz.Step(box, $"|{prefix}", GetType(context));
    }

    /// <summary>Constituents of X occur in ^nX as in X (Def. 11.5 iv); ^2 cancels a display (Def. 11.2 v).</summary>
    public void Classify(TILContext context, Position position, Occurrences occurrences)
    {
        occurrences.Add(position, this);
        if (position.Mentioned)
            expr.Classify(context, position, occurrences);
        else if (order > 1 && expr is Trivialization trivialization)
            trivialization.ClassifyExecuted(context, position, occurrences, order - 1, position);
        else if (order == 2 && expr is Composition { IsSubstitution: true } substitution)
            substitution.ClassifySubstitution(context, position, occurrences);
        else
            expr.Classify(context, position, occurrences);
    }
}

public class Composition(
    IExpr function,
    IExpr[] arguments
) : IExpr
{
    /// <summary>[Sub 'A 'v 'B]: the construction v-constructed by it is B with A substituted for v.</summary>
    public bool IsSubstitution =>
        function is Trivialization { Inner: Entity { Name: "Sub" } }
        && arguments is [_, Trivialization { Inner: Variable }, Trivialization];

    public TILType GetType(TILContext context) =>
        Viz.Apply(ToString(), function.ToString(), function.GetType(context),
            arguments.Select(a => (a.ToString(), a.GetType(context))).ToArray());

    /// <summary>Def. 2.5 Cn (iii): the highest order among X, Y1..Ym.</summary>
    public int Order(TILContext context) =>
        arguments.Select(a => a.Order(context)).Append(function.Order(context)).Max();

    public override string ToString()
    {
        return $"[{function} {string.Join(" ", arguments.Select(x => x.ToString()))}]";
    }

    public string DebugString()
    {
        var cnt = function.DebugString();
        var args_cnt = string.Join("\n  ", arguments.Select(x => x.DebugString().Replace("\n", "\n  ")));
        return $"Composition\n  {cnt.Replace("\n", "\n  ")}\n  {args_cnt}";
    }

    public string Visualize(TILContext context)
    {
        var left = new StringUtils.StringBox("[\n ");
        var right = new StringUtils.StringBox(function.Visualize(context));
        right.AddRow("|");
        left.Join(right);
        foreach (var argument in arguments)
        {
            left.AddColumn(" ");
            var inner = new StringUtils.StringBox(argument.Visualize(context));
            left.Join(inner);
        }

        var type = GetType(context).ToString();
        left.AddRow(" " + type.PadRight(Math.Max(0, left[^1].TrimEnd().Length - 2), '-') + "/");
        left.AddColumn("]", " ");
        return left.String();
    }

    /// <summary>Def. 11.5 iii: the Composition itself has intensional supposition, X extensional supposition,
    /// constituents of X and Yi keep theirs; X is applied, so one λ-closure of X is not generic (Def. 11.6 iii).</summary>
    public void Classify(TILContext context, Position position, Occurrences occurrences)
    {
        occurrences.Add(position, this);
        function.Classify(context, position.Function(), occurrences);
        foreach (var argument in arguments)
            argument.Classify(context, position.Argument(), occurrences);
    }

    /// <summary>
    /// ^2[Sub 'A 'v 'B]: A and B are used, not mentioned, because the substitution result B(A/v) is executed;
    /// B sits where the ^2 is, A as an argument inside it, and the replaced v is not a constituent of the result.
    /// </summary>
    public void ClassifySubstitution(TILContext context, Position position, Occurrences occurrences)
    {
        occurrences.Add(position, this);
        function.Classify(context, position.Function(), occurrences);

        var what = arguments[0];
        var variable = (Trivialization)arguments[1];
        var target = (Trivialization)arguments[2];
        var name = ((Variable)variable.Inner).Name;

        // 'A (or ''2): the displayed A ends up inside the result, so it is used; [Tr x] is classified as usual
        if (what is Trivialization trivialized)
            trivialized.ClassifyExecuted(context, position.Argument(), occurrences, 1, position.Argument());
        else
            what.Classify(context, position.Argument(), occurrences);
        variable.Classify(context, position.Argument(), occurrences);
        target.ClassifyExecuted(context, position.Argument(), occurrences, 1,
            position with { Substituted = position.SubstitutedVariables.Add(name) });
    }
}

public record TypedVariable(string Name, TILType? Type)
{
    public override string ToString() => Type is null ? Name : $"{Name}:{Type}";
}

/// <summary>Lambda abstraction [\x:T, y body].</summary>
public class Closure(
    IReadOnlyList<TypedVariable> variables,
    IExpr body
) : IExpr
{
    private (string Name, TILType Type)[] Bound(TILContext context) =>
        variables.Select(v => (v.Name,
            v.Type ?? context.LookupGlobalVariable(v.Name)
            ?? throw new TILException(
                $"in {this}: lambda variable '{v.Name}' has no type (write \\{v.Name}:Type or declare '{v.Name} -> Type.')")
        )).ToArray();

    public TILType GetType(TILContext context)
    {
        // Def. 2.4 iv: the λ-bound variables must be mutually distinct
        var duplicate = variables.GroupBy(v => v.Name).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new TILException($"in {this}: variable '{duplicate.Key}' is bound more than once");

        var bound = Bound(context);
        var bodyType = body.GetType(context.WithLocals(bound));
        return TILType.Function(bodyType, bound.Select(b => b.Type).ToArray());
    }

    /// <summary>Def. 2.5 Cn (iv): the highest order among x1..xm and the body.</summary>
    public int Order(TILContext context)
    {
        var bound = Bound(context);
        return bound.Select(b => b.Type.TypeOrder).Append(body.Order(context.WithLocals(bound))).Max();
    }

    private string Head => $"[\\{string.Join(",", variables)} ";

    public override string ToString() => $"{Head}{body}]";

    public string DebugString()
    {
        var cnt = body.DebugString();
        return $"Closure \\{string.Join(",", variables)}\n  {cnt.Replace("\n", "\n  ")}";
    }

    public string Visualize(TILContext context)
    {
        var head = Head;
        var left = new StringUtils.StringBox(head + "\n" + new string(' ', head.Length));
        left.Join(new StringUtils.StringBox(body.Visualize(context.WithLocals(Bound(context)))));

        var type = GetType(context).ToString();
        left.AddRow(" " + type.PadRight(Math.Max(0, left[^1].TrimEnd().Length - 2), '-') + "/");
        left.AddColumn("]", " ");
        return left.String();
    }

    /// <summary>Not applied: the function as a whole is at issue, so the body is λ-generic (intensional),
    /// unless the closure only abstracts over worlds/times.</summary>
    /// <summary>Def. 11.5 ii: the Closure itself has intensional supposition. Def. 11.6 ii: unless a Composition
    /// applies it, its body occurs in a generic (intensional) context.</summary>
    public void Classify(TILContext context, Position position, Occurrences occurrences)
    {
        occurrences.Add(position, this);
        ClassifyBody(context, position, occurrences, false);
    }

    /// <summary>
    /// The whole construction is a closure: the leading closures are not recorded. A leading λw λt is ignored
    /// entirely (Def. 11.8), any other leading λ still makes its body generic.
    /// </summary>
    public void ClassifyTopLevel(TILContext context, Position position, Occurrences occurrences) =>
        ClassifyBody(context, position, occurrences, true);

    private void ClassifyBody(TILContext context, Position position, Occurrences occurrences, bool topLevel)
    {
        var bound = Bound(context);
        var worldTime = bound.All(b => b.Type.type is TILTypeEnum.World or TILTypeEnum.Time);

        var bodyPosition = position with { FunctionPosition = false };
        if (position.Pending > 0)
            bodyPosition = bodyPosition with { Pending = position.Pending - 1 };
        else if (!(topLevel && worldTime))
            bodyPosition = bodyPosition with { Generic = position.Generic + 1 };

        var bodyContext = context.WithLocals(bound);
        if (topLevel && body is Closure inner)
            inner.ClassifyBody(bodyContext, bodyPosition, occurrences, true);
        else
            body.Classify(bodyContext, bodyPosition, occurrences);
    }
}

/// <summary>C@wt, i.e. [[C w] t].</summary>
public class IntensionalDescent(
    IExpr expr,
    string world,
    string time
) : IExpr
{
    public TILType GetType(TILContext context)
    {
        var whole = ToString();
        var withWorld = Viz.Apply(whole, expr.ToString(), expr.GetType(context),
            [(world, context.VariableType(world))]);
        return Viz.Apply(whole, $"[{expr} {world}]", withWorld,
            [(time, context.VariableType(time))]);
    }

    /// <summary>[[C w] t]: the highest order among C, w and t.</summary>
    public int Order(TILContext context) =>
        Math.Max(expr.Order(context),
            Math.Max(context.VariableType(world).TypeOrder, context.VariableType(time).TypeOrder));

    private string Suffix => $"@{world}{time}";

    public override string ToString() => $"{expr}{Suffix}";

    public string DebugString()
    {
        var cnt = expr.DebugString();
        return $"IntensionalDescent {world} {time}\n  {cnt.Replace("\n", "\n  ")}";
    }

    public string Visualize(TILContext context)
    {
        var inner = new StringUtils.StringBox(expr.Visualize(context));
        var box = Viz.Rows(inner.Select((row, i) => i == 0 ? row.TrimEnd() + Suffix : row));
        return Viz.Step(box, $"|{Suffix}", GetType(context));
    }

    /// <summary>C@wt is the Composition [[C w] t]: [C w] is applied to t and C to w (both extensional supposition),
    /// w and t are arguments (intensional supposition).</summary>
    public void Classify(TILContext context, Position position, Occurrences occurrences)
    {
        occurrences.Add(position, this);
        occurrences.Add(position.Function(), $"[{expr} {world}]");
        expr.Classify(context, position.Function(2), occurrences);
        occurrences.Add(position.Argument(), world);
        occurrences.Add(position.Argument(), time);
    }
}
