using System.Text.Json;
using MksMatchTracker.Core.Models;

namespace MksMatchTracker.Core.Services;

public static class StatsEventParser
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    public static StatsEvent? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, DocumentOptions);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!TryGetProperty(root, "Event", out JsonElement eventProperty) ||
                eventProperty.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string eventName = eventProperty.GetString()?.Trim() ?? string.Empty;
            if (eventName.Length == 0)
            {
                return null;
            }

            JsonElement data = EmptyObject();
            if (TryGetProperty(root, "Data", out JsonElement dataProperty))
            {
                if (dataProperty.ValueKind == JsonValueKind.Object)
                {
                    data = dataProperty.Clone();
                }
                else if (dataProperty.ValueKind == JsonValueKind.String)
                {
                    string? inner = dataProperty.GetString();
                    if (!string.IsNullOrWhiteSpace(inner))
                    {
                        using var innerDocument = JsonDocument.Parse(inner, DocumentOptions);
                        data = innerDocument.RootElement.Clone();
                    }
                }
            }

            return new StatsEvent(eventName, data);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static JsonElement EmptyObject()
    {
        using var document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }
}
