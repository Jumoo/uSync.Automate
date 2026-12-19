using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Automate.Core.Automations;
using Umbraco.Automate.Core.Settings;

namespace uSync.Automate.Services;

public sealed partial class SyncAutomateService
{
    // Sorted keys + indented output: determinism is a hard requirement for uSync's change
    // detection (it hashes the serialized XML), not a style preference.
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
    };

    public Dictionary<string, object?> StripStepSettings(string actionAlias, Dictionary<string, object?> settings)
        => _stripper.StripStepSettings(actionAlias, settings);

    /// <summary>
    /// Removes the trigger's sensitive settings, including the webhook authenticator's own
    /// settings (its secret or signing key), which Automate's stripper doesn't reach because they
    /// sit one level down. Never changes <paramref name="trigger"/>.
    /// </summary>
    public TriggerConfiguration? StripTrigger(TriggerConfiguration? trigger)
    {
        var stripped = _stripper.StripTrigger(trigger);
        if (stripped is null || FindKey(stripped.Settings, AuthenticatorKey) is not { } key) return stripped;

        if (ToJsonObject(stripped.Settings[key]) is not { } authenticator) return stripped;

        if (FindProperty(authenticator, "settings") is { } settingsKey && authenticator[settingsKey] is JsonObject settings)
        {
            var schema = _authenticators.GetByAlias(AuthenticatorAlias(authenticator))?.GetSettingsSchema();
            foreach (var field in settings.Select(p => p.Key).ToList())
            {
                // An authenticator this site doesn't know: drop all of its settings, as any could be a secret.
                if (schema is null || IsSensitive(schema, field))
                    settings.Remove(field);
            }
        }

        return new TriggerConfiguration
        {
            TriggerAlias = stripped.TriggerAlias,
            Settings = new Dictionary<string, object?>(stripped.Settings) { [key] = authenticator },
        };
    }

    /// <summary>
    /// Removes the sensitive settings of each notification channel (webhook signing secrets and
    /// the like). A channel this site doesn't know keeps none of its settings. Never changes
    /// <paramref name="notificationSettings"/>.
    /// </summary>
    public AutomationNotificationSettings StripNotificationSettings(AutomationNotificationSettings notificationSettings)
        => new()
        {
            Channels = [.. notificationSettings.Channels.Select(channel => new ChannelConfiguration
            {
                ChannelAlias = channel.ChannelAlias,
                IsEnabled = channel.IsEnabled,
                NotifyOn = channel.NotifyOn,
                Settings = _channels.GetByAlias(channel.ChannelAlias)?.GetSettingsSchema() is { } schema
                    ? channel.Settings.Where(s => !IsSensitive(schema, s.Key)).ToDictionary(s => s.Key, s => s.Value)
                    : [],
            })],
        };

    /// <summary>
    /// The uSync file holds no secrets, so an import keeps the secrets already on this site: the
    /// webhook authenticator's, when the trigger and authenticator are unchanged. Returns false
    /// when the authenticator needs a secret this site doesn't have.
    /// </summary>
    public bool RestoreTriggerSecrets(TriggerConfiguration incoming, TriggerConfiguration? existing)
    {
        if (FindKey(incoming.Settings, AuthenticatorKey) is not { } key || ToJsonObject(incoming.Settings[key]) is not { } authenticator)
            return true;

        var alias = AuthenticatorAlias(authenticator);
        var schema = _authenticators.GetByAlias(alias)?.GetSettingsSchema();
        if (schema is null) return true;

        var settings = SettingsObject(authenticator);

        if (existing is not null
            && existing.TriggerAlias.Equals(incoming.TriggerAlias, StringComparison.OrdinalIgnoreCase)
            && FindKey(existing.Settings, AuthenticatorKey) is { } existingKey
            && ToJsonObject(existing.Settings[existingKey]) is { } existingAuthenticator
            && AuthenticatorAlias(existingAuthenticator).Equals(alias, StringComparison.OrdinalIgnoreCase))
        {
            var existingSettings = SettingsObject(existingAuthenticator);
            foreach (var field in existingSettings.Select(p => p.Key).Where(k => IsSensitive(schema, k)).ToList())
            {
                if (FindProperty(settings, field) is null)
                    settings[field] = existingSettings[field]?.DeepClone();
            }
        }

        incoming.Settings[key] = JsonSerializer.SerializeToElement(authenticator);

        return schema.Fields.Where(f => f.IsSensitive).All(f => FindProperty(settings, f.PropertyName) is not null);
    }

    /// <summary>
    /// Keeps this site's channel secrets on import: a channel takes the sensitive settings of the
    /// existing channel with the same alias in the same position among channels of that alias.
    /// </summary>
    public void RestoreNotificationSecrets(AutomationNotificationSettings incoming, AutomationNotificationSettings? existing)
    {
        foreach (var group in incoming.Channels.GroupBy(c => c.ChannelAlias, StringComparer.OrdinalIgnoreCase))
        {
            var schema = _channels.GetByAlias(group.Key)?.GetSettingsSchema();
            if (schema is null) continue;

            var existingChannels = existing?.Channels
                .Where(c => c.ChannelAlias.Equals(group.Key, StringComparison.OrdinalIgnoreCase))
                .ToList() ?? [];

            foreach (var (channel, index) in group.Select((c, i) => (c, i)))
            {
                if (index >= existingChannels.Count) continue;
                var source = existingChannels[index].Settings;

                foreach (var field in schema.Fields.Where(f => f.IsSensitive))
                {
                    if (FindKey(channel.Settings, field.PropertyName) is null && FindKey(source, field.PropertyName) is { } sourceKey)
                        channel.Settings[sourceKey] = source[sourceKey];
                }
            }
        }
    }

    private const string AuthenticatorKey = "authenticator";

    // Automate's own default when a webhook trigger names no authenticator.
    private const string DefaultAuthenticatorAlias = "plain-secret";

    private static bool IsSensitive(EditableModelSchema schema, string field)
        => schema.Fields.Any(f => f.IsSensitive && f.PropertyName.Equals(field, StringComparison.OrdinalIgnoreCase));

    private static string? FindKey(IDictionary<string, object?> settings, string name)
        => settings.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string? FindProperty(JsonObject node, string name)
        => node.Select(p => p.Key).FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static JsonObject? ToJsonObject(object? value)
        => value is null ? null : JsonSerializer.SerializeToNode(value) as JsonObject;

    private static string AuthenticatorAlias(JsonObject authenticator)
        => FindProperty(authenticator, "alias") is { } key && authenticator[key] is JsonValue value && value.TryGetValue<string>(out var alias) && !string.IsNullOrWhiteSpace(alias)
            ? alias
            : DefaultAuthenticatorAlias;

    private static JsonObject SettingsObject(JsonObject authenticator)
    {
        if (FindProperty(authenticator, "settings") is { } key && authenticator[key] is JsonObject settings)
            return settings;

        var created = new JsonObject();
        authenticator["settings"] = created;
        return created;
    }

    /// <summary>Serializes a dictionary/value with sorted keys so identical data always produces identical text.</summary>
    public static string ToJson(object? value)
    {
        if (value is Dictionary<string, object?> dict)
        {
            var sorted = new SortedDictionary<string, object?>(dict, StringComparer.Ordinal);
            return JsonSerializer.Serialize(sorted, s_jsonOptions);
        }

        return JsonSerializer.Serialize(value, s_jsonOptions);
    }

    public static T? FromJson<T>(string? json)
        => string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json);

    public static Dictionary<string, object?> DictionaryFromJson(string? json)
        => string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? [];
}
