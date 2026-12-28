using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace MicroSugar.Mxui.Composition.Common;

/// <summary>Key/value parameters (Prism 8: <c>Prism.Common.IParameters</c>).</summary>
public interface IParameters : IEnumerable<KeyValuePair<string, object?>>
{
    void Add(string key, object? value);
    bool ContainsKey(string key);
    int Count { get; }
    IEnumerable<string> Keys { get; }
    [return: MaybeNull] T GetValue<T>(string key);
    IEnumerable<T> GetValues<T>(string key);
    bool TryGetValue<T>(string key, [MaybeNullWhen(false)] out T value);
}

/// <summary>
/// Ordered parameter list with Prism's semantics: keys may repeat (<see cref="GetValues{T}"/>),
/// lookups are ordinal, and values convert on read (enum from string/number, <see cref="IConvertible"/>).
/// </summary>
public abstract class ParametersBase : IParameters
{
    private readonly List<KeyValuePair<string, object?>> _entries = new();

    protected ParametersBase() { }

    /// <summary>Parses a query string such as <c>?id=3&amp;name=a%20b</c>.</summary>
    protected ParametersBase(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        var text = query!.TrimStart('?');
        foreach (var part in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            var key = Uri.UnescapeDataString(separator < 0 ? part : part.Substring(0, separator));
            var value = separator < 0 ? string.Empty : Uri.UnescapeDataString(part.Substring(separator + 1).Replace('+', ' '));
            if (key.Length > 0) _entries.Add(new(key, value));
        }
    }

    /// <summary>The first value with <paramref name="key"/>, or null.</summary>
    public object? this[string key]
    {
        get
        {
            foreach (var entry in _entries)
                if (string.Equals(entry.Key, key, StringComparison.Ordinal)) return entry.Value;
            return null;
        }
    }

    public int Count => _entries.Count;

    public IEnumerable<string> Keys => _entries.Select(e => e.Key);

    public void Add(string key, object? value)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        _entries.Add(new(key, value));
    }

    public bool ContainsKey(string key) => _entries.Any(e => string.Equals(e.Key, key, StringComparison.Ordinal));

    [return: MaybeNull]
    public T GetValue<T>(string key)
    {
        foreach (var entry in _entries)
            if (string.Equals(entry.Key, key, StringComparison.Ordinal))
                return Convert<T>(entry.Value);
        return default;
    }

    public IEnumerable<T> GetValues<T>(string key)
    {
        foreach (var entry in _entries)
            if (string.Equals(entry.Key, key, StringComparison.Ordinal))
                yield return Convert<T>(entry.Value)!;
    }

    public bool TryGetValue<T>(string key, [MaybeNullWhen(false)] out T value)
    {
        foreach (var entry in _entries)
        {
            if (!string.Equals(entry.Key, key, StringComparison.Ordinal)) continue;
            if (entry.Value is null)
            {
                value = default!;
                return !typeof(T).IsValueType || Nullable.GetUnderlyingType(typeof(T)) is not null;
            }
            if (TryConvert(entry.Value, out value)) return true;
        }
        value = default;
        return false;
    }

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => _entries.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Copies all entries of <paramref name="other"/> that are not already present.</summary>
    protected internal void MergeFrom(IEnumerable<KeyValuePair<string, object?>>? other)
    {
        if (other is null) return;
        foreach (var entry in other)
            if (!ContainsKey(entry.Key)) _entries.Add(entry);
    }

    /// <summary>Query-string form of the parameters (values via <see cref="object.ToString"/>).</summary>
    public override string ToString()
    {
        if (_entries.Count == 0) return string.Empty;
        var builder = new StringBuilder("?");
        foreach (var entry in _entries)
        {
            if (builder.Length > 1) builder.Append('&');
            builder.Append(Uri.EscapeDataString(entry.Key)).Append('=')
                .Append(Uri.EscapeDataString(System.Convert.ToString(entry.Value, CultureInfo.InvariantCulture) ?? string.Empty));
        }
        return builder.ToString();
    }

    [return: MaybeNull]
    private static T Convert<T>(object? value)
    {
        if (value is null) return default;
        if (TryConvert(value, out T result)) return result;
        throw new InvalidCastException($"Parameter value of type '{value.GetType().FullName}' cannot be converted to '{typeof(T).FullName}'.");
    }

    private static bool TryConvert<T>(object value, out T result)
    {
        if (value is T typed) { result = typed; return true; }
        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        try
        {
            object converted;
            if (target.IsEnum)
                converted = value is string text ? Enum.Parse(target, text, ignoreCase: true) : Enum.ToObject(target, value);
            else if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(target))
                converted = System.Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
            else { result = default!; return false; }
            result = (T)converted;
            return true;
        }
        catch (Exception error) when (error is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            result = default!;
            return false;
        }
    }
}
