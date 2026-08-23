namespace SharpToon.Linq;

/// <summary>The six value kinds of the JSON data model that TOON encodes.</summary>
public enum ToonValueKind
{
    /// <summary>The <c>null</c> literal.</summary>
    Null = 0,

    /// <summary>A string.</summary>
    String = 1,

    /// <summary>A number.</summary>
    Number = 2,

    /// <summary>A boolean.</summary>
    Boolean = 3,

    /// <summary>An object (ordered mapping from string keys to values).</summary>
    Object = 4,

    /// <summary>An array (ordered sequence of values).</summary>
    Array = 5,
}
