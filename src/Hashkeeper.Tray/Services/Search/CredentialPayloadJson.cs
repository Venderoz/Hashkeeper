using System.IO;
using System.Text.Json;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Defines and reads the JSON payload encrypted by CredentialEncryptor.
/// Canonical property names are camelCase: name, websiteUrl, login and password.
/// </summary>
/// <remarks>
/// The current project does not yet have an entry-creation/serialization flow.
/// This reader establishes the payload contract that future entry creation must use.
/// </remarks>
internal static class CredentialPayloadJson
{
    internal const string NameProperty = "name";
    internal const string WebsiteUrlProperty = "websiteUrl";
    internal const string LoginProperty = "login";
    internal const string PasswordProperty = "password";

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 16
    };

    internal static (string Name, string? WebsiteUrl) ReadSearchFields(
        ReadOnlyMemory<byte> utf8Json)
    {
        using var document = JsonDocument.Parse(utf8Json, DocumentOptions);
        var root = GetObjectRoot(document);

        var name = ReadRequiredString(root, NameProperty);
        var websiteUrl = ReadOptionalString(root, WebsiteUrlProperty);

        return (name, websiteUrl);
    }

    internal static string? ReadOptionalStringProperty(
        ReadOnlyMemory<byte> utf8Json,
        string propertyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);

        using var document = JsonDocument.Parse(utf8Json, DocumentOptions);
        var root = GetObjectRoot(document);
        return ReadOptionalString(root, propertyName);
    }

    private static JsonElement GetObjectRoot(JsonDocument document)
    {
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Credential payload must be a JSON object.");
        }

        return root;
    }

    private static string ReadRequiredString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException(
                $"Credential payload is missing the required '{propertyName}' string property.");
        }

        var value = property.GetString();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException(
                $"Credential payload property '{propertyName}' must not be empty.");
        }

        return value;
    }

    private static string? ReadOptionalString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var property) ||
            property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException(
                $"Credential payload property '{propertyName}' must be a string or null.");
        }

        return property.GetString();
    }
}
