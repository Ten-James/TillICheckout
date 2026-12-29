namespace TillICheckout.Nodes;

public abstract record Sentence;

public record TypeDefinition(string Name, TILType Type) : Sentence;

public record EntityDefinition(IReadOnlyList<string> Names, TILType Type) : Sentence;

public record GlobalVariableDefinition(IReadOnlyList<string> Names, TILType Type) : Sentence;

public record ConstructionSentence(IExpr Construction) : Sentence;
