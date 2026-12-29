using System.Collections.Immutable;
using TillICheckout.Nodes;

namespace TillICheckout;

/// <summary>
/// Context container: type definitions, entities, global (default) variable types
/// and the lambda-bound variables of the currently checked closure.
/// </summary>
public class TILContext
{
    private readonly Dictionary<string, TILType> typeDefinitions;
    private readonly Dictionary<string, TILType> entities;
    private readonly Dictionary<string, TILType> globalVariables;
    private readonly ImmutableDictionary<string, TILType> localVariables;

    public TILContext() : this(new(), new(), new(), ImmutableDictionary<string, TILType>.Empty)
    {
        DeclareBuiltins();
    }

    private TILContext(
        Dictionary<string, TILType> typeDefinitions,
        Dictionary<string, TILType> entities,
        Dictionary<string, TILType> globalVariables,
        ImmutableDictionary<string, TILType> localVariables)
    {
        this.typeDefinitions = typeDefinitions;
        this.entities = entities;
        this.globalVariables = globalVariables;
        this.localVariables = localVariables;
    }

    /// <summary>Child context with lambda-bound variables (shares all definitions).</summary>
    public TILContext WithLocals(IEnumerable<(string Name, TILType Type)> variables) =>
        new(typeDefinitions, entities, globalVariables,
            localVariables.SetItems(variables.Select(v => KeyValuePair.Create(v.Name, v.Type))));

    public TILType? LookupTypeDefinition(string name) => typeDefinitions.GetValueOrDefault(name);

    public TILType? LookupGlobalVariable(string name) => globalVariables.GetValueOrDefault(name);

    public TILType EntityType(string name) =>
        entities.TryGetValue(name, out var type)
            ? type
            : throw new TILException($"entity '{name}' is not declared");

    public TILType VariableType(string name) =>
        localVariables.TryGetValue(name, out var type) || globalVariables.TryGetValue(name, out type)
            ? type
            : throw new TILException(
                $"variable '{name}' has no type (bind it in a typed lambda or declare '{name} -> Type.')");

    public TILType GetType(IExpr expr) => expr.GetType(this);

    /// <summary>Executes one sentence and returns what should be printed.</summary>
    public string Run(Sentence sentence)
    {
        switch (sentence)
        {
            case TypeDefinition d:
                typeDefinitions[d.Name] = d.Type;
                return Highlighter.Highlight($"TypeDef {d.Name} := {d.Type}", this);
            case EntityDefinition d:
                foreach (var name in d.Names) entities[name] = d.Type;
                return $"{Ansi.Color(string.Join(", ", d.Names), Ansi.Green)} / {Highlighter.Highlight(d.Type.ToString(), this)}";
            case GlobalVariableDefinition d:
                foreach (var name in d.Names) globalVariables[name] = d.Type;
                return Highlighter.Highlight($"{string.Join(", ", d.Names)} -> {d.Type}", this);
            case ConstructionSentence c:
                c.Construction.GetType(this);
                var occurrences = new Occurrences();
                if (c.Construction is Closure closure)
                    closure.ClassifyTopLevel(this, new Position(), occurrences);
                else
                    c.Construction.Classify(this, new Position(), occurrences);
                return Highlighter.Highlight(c.Construction.Visualize(this), this) + "\n\n" + occurrences.Format(this);
            default:
                throw new ArgumentOutOfRangeException(nameof(sentence));
        }
    }

    private void DeclareBuiltins()
    {
        Builtin("Bool", "True", "False");
        Builtin("(Bool Bool)", "Not");
        Builtin("(Bool Bool Bool)", "And", "Or", "Implies");
        Builtin("(Bool (Bool Any1))", "ForAll", "Exist");
        Builtin("((Bool (Bool Any1)) (Bool Any1))", "Every", "Some", "No");
        Builtin("(Any1 (Bool Any1))", "Sing");
        Builtin("(* * * *)", "Sub");
        Builtin("(* Any1)", "Tr");
        Builtin("(Bool *)", "TrueC", "FalseC", "ImproperC");
        Builtin("(Bool Bool@tw)@tw", "TrueP", "FalseP", "UndefP");
        Builtin("(Int Real)", "ToInt");
        Builtin("(Any1 Any1 Any1)", "+", "-", "*", "/");
        Builtin("(Bool Any1 Any1)", "=");
    }

    private void Builtin(string type, params string[] names)
    {
        var parsed = TILParser.ParseType(type, this);
        foreach (var name in names) entities[name] = parsed;
    }
}
