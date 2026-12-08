using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hashkeeper.Tray.Services.Entries;

/// <summary>
/// The JSON object that <c>CredentialEncryptor</c> encrypts for each entry (docs/crypto.md §7.1).
/// </summary>
/// <remarks>
/// Properties: <c>name</c> (required), <c>websiteUrl</c>, <c>login</c>, <c>password</c>, <c>notes</c>
/// (optional strings). Unknown properties are kept and written back unchanged.
/// </remarks>
internal static class EntryPayload
{
    internal const string NameProperty = "name";
    internal const string WebsiteUrlProperty = "websiteUrl";
    internal const string LoginProperty = "login";
    internal const string PasswordProperty = "password";
    internal const string NotesProperty = "notes";

    private static readonly string[] KnownProperties =
        [NameProperty, WebsiteUrlProperty, LoginProperty, PasswordProperty, NotesProperty];

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = false };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 16,
    };

    internal readonly record struct Fields(
        string Name,
        string? WebsiteUrl,
        string? Login,
        string? Password,
        string? Notes,
        JsonObject? Extra);

    /// <summary>Parses a decrypted payload.</summary>
    /// <exception cref="InvalidDataException">The payload is not an object or <c>name</c> is missing.</exception>
    internal static Fields Read(ReadOnlySpan<byte> utf8Json)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(utf8Json, NodeOptions, DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The entry payload is not valid JSON.", ex);
        }

        if (node is not JsonObject root)
        {
            throw new InvalidDataException("The entry payload must be a JSON object.");
        }

        var name = ReadString(root, NameProperty);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidDataException("The entry payload has no name.");
        }

        JsonObject? extra = null;
        foreach (var (key, value) in root)
        {
            if (!KnownProperties.Contains(key))
            {
                extra ??= [];
                extra[key] = value?.DeepClone();
            }
        }

        return new Fields(
            name,
            ReadString(root, WebsiteUrlProperty),
            ReadString(root, LoginProperty),
            ReadString(root, PasswordProperty),
            ReadString(root, NotesProperty),
            extra);
    }

    /// <summary>Serialises the fields; empty optional values are left out.</summary>
    internal static byte[] Write(EntryDraft draft, JsonObject? extra)
    {
        var root = new JsonObject();
        if (extra is not null)
        {
            foreach (var (key, value) in extra)
            {
                root[key] = value?.DeepClone();
            }
        }

        root[NameProperty] = draft.Name;
        SetOptional(root, WebsiteUrlProperty, draft.WebsiteUrl);
        SetOptional(root, LoginProperty, draft.Login);
        SetOptional(root, PasswordProperty, draft.Password);
        SetOptional(root, NotesProperty, draft.Notes);

        return JsonSerializer.SerializeToUtf8Bytes(root);
    }

    private static void SetOptional(JsonObject root, string property, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            root.Remove(property);
        }
        else
        {
            root[property] = value;
        }
    }

    private static string? ReadString(JsonObject root, string property)
    {
        if (!root.TryGetPropertyValue(property, out var value) || value is null)
        {
            return null;
        }

        if (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text))
        {
            return text;
        }

        throw new InvalidDataException($"The entry property '{property}' must be a string.");
    }
}
