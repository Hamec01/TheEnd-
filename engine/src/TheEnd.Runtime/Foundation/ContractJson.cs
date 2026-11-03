using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

public static class ContractJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 64
    };
    private static readonly JsonDocument Schema = JsonDocument.Parse(FoundationSchema.Json);
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Copy<T>(T value) => Read<T>(Write(value));
    // Repository state has already passed schema/semantic validation. A defensive
    // copy must not walk the complete JSON schema again on every map click.
    internal static T CloneTrusted<T>(T value) => JsonSerializer.Deserialize<T>(Write(value), Options)
        ?? throw new InvalidDataException("Пустые данные.");
    public static T Read<T>(string json)
    {
        using var doc = JsonDocument.Parse(json, new() { MaxDepth = 64 });
        if (Schema.RootElement.GetProperty("$defs").TryGetProperty(typeof(T).Name, out var schema))
            Validate(doc.RootElement, schema, "$ ");
        return JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidDataException("Пустые данные.");
    }
    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static void Validate(JsonElement value, JsonElement schema, string path)
    {
        void Fail() => throw new InvalidDataException($"Некорректное поле контракта: {path}");
        if (schema.TryGetProperty("$ref", out var reference))
        {
            Validate(value, Schema.RootElement.GetProperty("$defs").GetProperty(reference.GetString()!.Split('/')[^1]), path);
            return;
        }
        var type = schema.GetProperty("type");
        var types = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()).ToArray() : [type.GetString()];
        var actual = value.ValueKind switch
        {
            JsonValueKind.Null => "null", JsonValueKind.String => "string", JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean", JsonValueKind.Object => "object", JsonValueKind.Array => "array", _ => "invalid"
        };
        if (!types.Contains(actual) && !(actual == "number" && types.Contains("integer") && value.TryGetInt64(out _))) Fail();
        if (schema.TryGetProperty("enum", out var values) && !values.EnumerateArray().Any(v => JsonElement.DeepEquals(v, value))) Fail();
        if (actual == "null") return;
        if (actual == "object")
        {
            var props = schema.GetProperty("properties");
            foreach (var required in schema.GetProperty("required").EnumerateArray())
                if (!value.TryGetProperty(required.GetString()!, out _)) Fail();
            var seen = new HashSet<string>();
            foreach (var prop in value.EnumerateObject())
            {
                if (!seen.Add(prop.Name) || !props.TryGetProperty(prop.Name, out _)) Fail();
                Validate(prop.Value, props.GetProperty(prop.Name), path + "." + prop.Name);
            }
        }
        if (actual == "array")
        {
            var length = value.GetArrayLength();
            if (schema.TryGetProperty("minItems", out var min) && length < min.GetInt32() || schema.TryGetProperty("maxItems", out var max) && length > max.GetInt32()) Fail();
            var i = 0;
            foreach (var item in value.EnumerateArray()) Validate(item, schema.GetProperty("items"), path + $"[{i++}]");
        }
        if (actual == "string")
        {
            var text = value.GetString()!;
            if (schema.TryGetProperty("minLength", out var min) && text.Length < min.GetInt32() || schema.TryGetProperty("maxLength", out var max) && text.Length > max.GetInt32()) Fail();
            if (schema.TryGetProperty("pattern", out var pattern) && !Regex.IsMatch(text, pattern.GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))) Fail();
        }
        if (actual == "number")
        {
            var number = value.GetDouble();
            if (!double.IsFinite(number) || schema.TryGetProperty("minimum", out var min) && number < min.GetDouble() || schema.TryGetProperty("maximum", out var max) && number > max.GetDouble()) Fail();
        }
    }
}

public static class AtomicJsonFile
{
    public static void Write(string path, string json, Action? beforeReplace = null)
        => WriteBytes(path, Encoding.UTF8.GetBytes(json), beforeReplace);
    public static void WriteBytes(string path, byte[] bytes, Action? beforeReplace = null)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes); file.Flush(flushToDisk: true);
            }
            beforeReplace?.Invoke();
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
