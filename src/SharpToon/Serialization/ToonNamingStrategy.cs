using System.Text;

namespace SharpToon.Serialization;

/// <summary>Maps CLR member names to TOON keys.</summary>
public abstract class ToonNamingStrategy
{
    /// <summary>Leaves member names untouched.</summary>
    public static ToonNamingStrategy Default { get; } = new DefaultNamingStrategy();

    /// <summary><c>userName</c></summary>
    public static ToonNamingStrategy CamelCase { get; } = new CamelCaseNamingStrategy();

    /// <summary><c>user_name</c></summary>
    public static ToonNamingStrategy SnakeCase { get; } = new SeparatedNamingStrategy('_');

    /// <summary><c>user-name</c></summary>
    public static ToonNamingStrategy KebabCase { get; } = new SeparatedNamingStrategy('-');

    /// <summary>Converts a CLR member name to the key used in the document.</summary>
    public abstract string GetPropertyName(string name);

    private sealed class DefaultNamingStrategy : ToonNamingStrategy
    {
        public override string GetPropertyName(string name) => name;
    }

    private sealed class CamelCaseNamingStrategy : ToonNamingStrategy
    {
        public override string GetPropertyName(string name)
        {
            if (name.Length == 0 || !char.IsUpper(name[0]))
            {
                return name;
            }

            return string.Create(name.Length, name, static (span, source) =>
            {
                source.AsSpan().CopyTo(span);
                int i = 0;
                while (i < span.Length && char.IsUpper(span[i]) && (i + 1 == span.Length || char.IsUpper(span[i + 1])))
                {
                    span[i] = char.ToLowerInvariant(span[i]);
                    i++;
                }

                if (i == 0)
                {
                    span[0] = char.ToLowerInvariant(span[0]);
                }
            });
        }
    }

    private sealed class SeparatedNamingStrategy(char separator) : ToonNamingStrategy
    {
        public override string GetPropertyName(string name)
        {
            if (name.Length == 0)
            {
                return name;
            }

            var builder = new StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (char.IsUpper(c))
                {
                    bool previousIsLower = i > 0 && !char.IsUpper(name[i - 1]) && name[i - 1] != separator;
                    bool nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                    if (i > 0 && (previousIsLower || nextIsLower))
                    {
                        builder.Append(separator);
                    }

                    builder.Append(char.ToLowerInvariant(c));
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }
    }
}
