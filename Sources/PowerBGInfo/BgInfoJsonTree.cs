#if NET472
using System.Web.Script.Serialization;
#else
using System.IO;
using System.Text;
using System.Text.Json;
#endif

namespace PowerBGInfo;

/// <summary>JSON as plain dictionaries, lists and scalars, for work that needs the keys the author wrote.</summary>
internal static class BgInfoJsonTree {
    public static IDictionary<string, object?> Parse(string json) {
#if NET472
        var root = Convert(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json));
#else
        using var document = JsonDocument.Parse(json);
        var root = Convert(document.RootElement);
#endif
        return root as IDictionary<string, object?> ?? NewObject();
    }

    public static string Write(IDictionary<string, object?> root) {
#if NET472
        return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(root);
#else
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true })) Write(writer, root);
        return Encoding.UTF8.GetString(stream.ToArray());
#endif
    }

    public static bool AreEqual(object? left, object? right) {
        if (left is IDictionary<string, object?> leftObject && right is IDictionary<string, object?> rightObject) {
            return leftObject.Count == rightObject.Count &&
                leftObject.All(pair => rightObject.TryGetValue(pair.Key, out var value) && AreEqual(pair.Value, value));
        }
        if (left is IList<object?> leftList && right is IList<object?> rightList) {
            return leftList.Count == rightList.Count && leftList.Zip(rightList, AreEqual).All(equal => equal);
        }
        // An object or list has no scalar text, so it must not look the same as a missing value.
        if (left == null || right == null) return left == null && right == null;
        return ScalarText(left) is { } text && text == ScalarText(right);
    }

    /// <summary>The text of a string or number, or null for anything else.</summary>
    public static string? ScalarText(object? value) {
#if !NET472
        if (value is JsonElement element) {
            return element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText();
        }
#endif
        return value is null or IDictionary<string, object?> or IList<object?> ? null
            : System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, object?> NewObject() => new(StringComparer.OrdinalIgnoreCase);

#if NET472
    private static object? Convert(object? value) {
        if (value is IDictionary<string, object> source) {
            var result = NewObject();
            foreach (var pair in source) result[pair.Key] = Convert(pair.Value);
            return result;
        }
        return value is object[] items ? items.Select(Convert).ToList() : value;
    }
#else
    private static object? Convert(JsonElement element) {
        switch (element.ValueKind) {
            case JsonValueKind.Object:
                var result = NewObject();
                foreach (var property in element.EnumerateObject()) result[property.Name] = Convert(property.Value);
                return result;
            case JsonValueKind.Array:
                return element.EnumerateArray().Select(Convert).ToList();
            case JsonValueKind.Null:
                return null;
            default:
                return element.Clone();
        }
    }

    private static void Write(Utf8JsonWriter writer, object? value) {
        switch (value) {
            case IDictionary<string, object?> node:
                writer.WriteStartObject();
                foreach (var pair in node) {
                    writer.WritePropertyName(pair.Key);
                    Write(writer, pair.Value);
                }
                writer.WriteEndObject();
                break;
            case IList<object?> items:
                writer.WriteStartArray();
                foreach (var item in items) Write(writer, item);
                writer.WriteEndArray();
                break;
            case JsonElement element:
                element.WriteTo(writer);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }
#endif
}
