using System.Text.Json;
using System.Text.Json.Nodes;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Ẩn thông tin nhạy cảm trong ConfigJson khi trả về API và giữ nguyên bí mật cũ khi client gửi placeholder "***".
/// </summary>
public static class ConfigJsonRedactor
{
    public const string RedactedPlaceholder = "***";

    private static readonly string[] SensitiveKeyFragments =
    {
        "apikey",
        "smtppassword",
        "smtppass",
        "password",
        "authorization",
        "token",
        "secret"
    };

    public static bool IsSensitiveKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var normalized = key.Trim().ToLowerInvariant();
        return SensitiveKeyFragments.Any(f => normalized.Contains(f, StringComparison.Ordinal));
    }

    public static string MaskSecrets(string? configJson)
    {
        if (string.IsNullOrWhiteSpace(configJson)) return "{}";
        try
        {
            var node = JsonNode.Parse(configJson);
            if (node == null) return "{}";
            MaskNode(node);
            return node.ToJsonString();
        }
        catch (JsonException)
        {
            return "{}";
        }
    }

    public static string MergePreservingSecrets(string? existingJson, string? incomingJson)
    {
        var rawIncoming = string.IsNullOrWhiteSpace(incomingJson) ? "{}" : incomingJson.Trim();
        try
        {
            var incomingNode = JsonNode.Parse(rawIncoming);
            if (incomingNode == null) return "{}";

            JsonNode? existingNode = null;
            if (!string.IsNullOrWhiteSpace(existingJson))
            {
                try
                {
                    existingNode = JsonNode.Parse(existingJson);
                }
                catch (JsonException)
                {
                    existingNode = null;
                }
            }

            RestoreMaskedValues(incomingNode, existingNode);
            return incomingNode.ToJsonString();
        }
        catch (JsonException)
        {
            return rawIncoming;
        }
    }

    public static object ToSafeJobDto(ScheduledJob j) => new
    {
        j.Id,
        j.Code,
        j.Name,
        j.JobType,
        j.Category,
        j.ScheduleCron,
        j.IntervalMinutes,
        j.IsEnabled,
        ConfigJson = MaskSecrets(j.ConfigJson),
        j.LastRunAt,
        j.LastStatus,
        j.LastSummary,
        j.TotalRuns,
        j.CreatedAt
    };

    private static void MaskNode(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            var keys = obj.Select(kv => kv.Key).ToList();
            foreach (var key in keys)
            {
                var child = obj[key];
                if (child == null) continue;

                if (IsSensitiveKey(key) && child is JsonValue)
                {
                    var valStr = child.GetValue<object?>()?.ToString();
                    if (!string.IsNullOrEmpty(valStr))
                    {
                        obj[key] = RedactedPlaceholder;
                    }
                }
                else
                {
                    MaskNode(child);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item != null) MaskNode(item);
            }
        }
    }

    private static void RestoreMaskedValues(JsonNode incoming, JsonNode? existing)
    {
        if (incoming is JsonObject inObj && existing is JsonObject exObj)
        {
            var keys = inObj.Select(kv => kv.Key).ToList();
            foreach (var key in keys)
            {
                var inChild = inObj[key];
                var exChild = exObj[key];
                if (inChild == null || exChild == null) continue;

                if (IsSensitiveKey(key) && inChild is JsonValue && exChild is JsonValue)
                {
                    var inStr = inChild.GetValue<object?>()?.ToString();
                    if (string.Equals(inStr, RedactedPlaceholder, StringComparison.Ordinal))
                    {
                        inObj[key] = exChild.DeepClone();
                    }
                }
                else
                {
                    RestoreMaskedValues(inChild, exChild);
                }
            }
        }
        else if (incoming is JsonArray inArr && existing is JsonArray exArr)
        {
            var len = Math.Min(inArr.Count, exArr.Count);
            for (var i = 0; i < len; i++)
            {
                if (inArr[i] != null && exArr[i] != null)
                {
                    RestoreMaskedValues(inArr[i]!, exArr[i]);
                }
            }
        }
    }
}
