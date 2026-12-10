namespace Game.Core.Exceptions;

/// <summary>
/// Thrown when attempting to create an account or character with a name that is already taken.
/// </summary>
public sealed class DuplicateNameException : Exception
{
    public DuplicateNameException(string entityType, string name)
        : base($"A {entityType} named \"{name}\" already exists.")
    {
        EntityType = entityType;
        AttemptedName = name;
    }

    public string EntityType { get; }

    public string AttemptedName { get; }
}
