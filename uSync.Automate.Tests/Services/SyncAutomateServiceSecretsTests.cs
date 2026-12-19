using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Umbraco.Automate.Core;
using Umbraco.Automate.Core.Automations;
using Umbraco.Automate.Core.Automations.Transfer;
using Umbraco.Automate.Core.Connections;
using Umbraco.Automate.Core.Notifications.Channels;
using Umbraco.Automate.Core.Settings;
using Umbraco.Automate.Core.Triggers.Webhooks;
using Umbraco.Automate.Core.Workspaces;
using Umbraco.Cms.Core.Services;
using uSync.Automate.Services;

namespace uSync.Automate.Tests.Services;

[TestFixture]
public class SyncAutomateServiceSecretsTests
{
    private const string Secret = "do-not-export-me";

    private static EditableModelSchema SchemaWithSecret(string field) => new()
    {
        Fields =
        [
            new EditableModelFieldDescriptor { Label = field, PropertyName = field, IsSensitive = true },
            new EditableModelFieldDescriptor { Label = "Url", PropertyName = "Url" },
        ],
    };

    private static SyncAutomateService CreateService()
    {
        var stripper = new Mock<ISensitiveSettingsStripper>();
        stripper.Setup(s => s.StripTrigger(It.IsAny<TriggerConfiguration?>())).Returns((TriggerConfiguration? t) => t);

        var plainSecret = Mock.Of<IWebhookAuthenticator>(a => a.Alias == "plain-secret" && a.GetSettingsSchema() == SchemaWithSecret("Secret"));
        var hmac = Mock.Of<IWebhookAuthenticator>(a => a.Alias == "hmac-sha256" && a.GetSettingsSchema() == SchemaWithSecret("SigningKey"));
        var webhookChannel = Mock.Of<INotificationChannel>(c => c.Alias == "webhook" && c.GetSettingsSchema() == SchemaWithSecret("Secret"));

        return new SyncAutomateService(
            Mock.Of<IAutomationService>(),
            Mock.Of<IWorkspaceService>(),
            Mock.Of<IWorkspaceGroupService>(),
            Mock.Of<IConnectionService>(),
            stripper.Object,
            new WebhookAuthenticatorCollection(() => [plainSecret, hmac]),
            new NotificationChannelCollection(() => [webhookChannel]),
            Mock.Of<IUserGroupService>(),
            Mock.Of<IUserService>(),
            new AutomateReadinessSignal(),
            NullLogger<SyncAutomateService>.Instance);
    }

    private static TriggerConfiguration WebhookTrigger(string authenticatorAlias, string secretField, string? secret) => new()
    {
        TriggerAlias = "umbracoAutomate.webhook",
        Settings = new Dictionary<string, object?>
        {
            ["allowedMethod"] = "POST",
            ["authenticator"] = new WebhookAuthenticatorConfig
            {
                Alias = authenticatorAlias,
                Settings = secret is null ? [] : new Dictionary<string, object?> { [secretField] = secret },
            },
        },
    };

    // What an import reads back from the uSync file.
    private static TriggerConfiguration RoundTrip(TriggerConfiguration trigger) => new()
    {
        TriggerAlias = trigger.TriggerAlias,
        Settings = SyncAutomateService.DictionaryFromJson(SyncAutomateService.ToJson(trigger.Settings)),
    };

    private static string AuthenticatorJson(TriggerConfiguration trigger) => JsonSerializer.Serialize(trigger.Settings["authenticator"]);

    [TestCase("plain-secret", "secret")]
    [TestCase("hmac-sha256", "signingKey")]
    public void StripTrigger_RemovesTheAuthenticatorSecret(string alias, string field)
    {
        var stripped = CreateService().StripTrigger(WebhookTrigger(alias, field, Secret))!;

        Assert.That(SyncAutomateService.ToJson(stripped.Settings), Does.Not.Contain(Secret));
        Assert.That(SyncAutomateService.ToJson(stripped.Settings), Does.Contain("POST"));
        Assert.That(AuthenticatorJson(stripped), Does.Contain(alias));
    }

    [Test]
    public void StripTrigger_UnknownAuthenticator_RemovesAllItsSettings()
    {
        var stripped = CreateService().StripTrigger(WebhookTrigger("someone-elses", "token", Secret))!;

        Assert.That(SyncAutomateService.ToJson(stripped.Settings), Does.Not.Contain(Secret));
    }

    [Test]
    public void StripTrigger_DoesNotChangeTheLiveTrigger()
    {
        var trigger = WebhookTrigger("plain-secret", "Secret", Secret);

        CreateService().StripTrigger(trigger);

        Assert.That(JsonSerializer.Serialize(trigger.Settings), Does.Contain(Secret));
    }

    [Test]
    public void StripNotificationSettings_RemovesChannelSecretsAndKeepsTheRest()
    {
        var settings = new AutomationNotificationSettings
        {
            Channels =
            [
                new ChannelConfiguration { ChannelAlias = "webhook", Settings = new() { ["Url"] = "https://example.test/hook", ["Secret"] = Secret } },
                new ChannelConfiguration { ChannelAlias = "unknown", Settings = new() { ["token"] = Secret } },
            ],
        };

        var json = SyncAutomateService.ToJson(CreateService().StripNotificationSettings(settings));

        Assert.That(json, Does.Not.Contain(Secret));
        Assert.That(json, Does.Contain("https://example.test/hook"));
        Assert.That(settings.Channels[0].Settings["Secret"], Is.EqualTo(Secret), "the live settings must not change");
    }

    [Test]
    public void RestoreTriggerSecrets_KeepsTheExistingSecret()
    {
        var service = CreateService();
        var existing = WebhookTrigger("plain-secret", "Secret", Secret);
        var incoming = RoundTrip(service.StripTrigger(existing)!);

        var complete = service.RestoreTriggerSecrets(incoming, existing);

        Assert.That(complete, Is.True);
        Assert.That(AuthenticatorJson(incoming), Does.Contain(Secret));
    }

    [Test]
    public void RestoreTriggerSecrets_NewTrigger_ReportsTheMissingSecret()
    {
        var service = CreateService();
        var incoming = RoundTrip(service.StripTrigger(WebhookTrigger("plain-secret", "Secret", Secret))!);

        Assert.That(service.RestoreTriggerSecrets(incoming, existing: null), Is.False);
        Assert.That(AuthenticatorJson(incoming), Does.Not.Contain(Secret));
    }

    [Test]
    public void RestoreTriggerSecrets_DifferentAuthenticator_DoesNotCarryTheSecretAcross()
    {
        var service = CreateService();
        var existing = WebhookTrigger("plain-secret", "Secret", Secret);
        var incoming = RoundTrip(service.StripTrigger(WebhookTrigger("hmac-sha256", "SigningKey", "other"))!);

        Assert.That(service.RestoreTriggerSecrets(incoming, existing), Is.False);
        Assert.That(AuthenticatorJson(incoming), Does.Not.Contain(Secret));
    }

    [Test]
    public void RestoreTriggerSecrets_SecretInTheFile_IsKept()
    {
        var incoming = RoundTrip(WebhookTrigger("plain-secret", "Secret", "from-an-older-export"));

        Assert.That(CreateService().RestoreTriggerSecrets(incoming, WebhookTrigger("plain-secret", "Secret", Secret)), Is.True);
        Assert.That(AuthenticatorJson(incoming), Does.Contain("from-an-older-export"));
    }

    [Test]
    public void RestoreNotificationSecrets_KeepsTheExistingChannelSecret()
    {
        var existing = new AutomationNotificationSettings
        {
            Channels = [new ChannelConfiguration { ChannelAlias = "webhook", Settings = new() { ["Url"] = "https://example.test/hook", ["Secret"] = Secret } }],
        };
        var service = CreateService();
        var incoming = SyncAutomateService.FromJson<AutomationNotificationSettings>(SyncAutomateService.ToJson(service.StripNotificationSettings(existing)))!;

        service.RestoreNotificationSecrets(incoming, existing);

        Assert.That(incoming.Channels[0].Settings["Secret"], Is.EqualTo(Secret));
    }
}
