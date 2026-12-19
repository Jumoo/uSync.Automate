using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using uSync.Automate.Actions.Actions;
using uSync.Automate.Actions.Configuration;
using uSync.Automate.Actions.Services;
using uSync.BackOffice.Configuration;
using uSync.BackOffice.Services;

namespace uSync.Automate.Tests.Actions;

/// <summary>Builds a <see cref="uSyncRunner"/> whose file service maps relative folders under a fake site root.</summary>
internal static class TestRunners
{
    public static readonly string SiteRoot = Path.Combine(Path.GetTempPath(), "usync-automate-tests", "site");

    public static Mock<ISyncFileService> FileService()
    {
        var fileService = new Mock<ISyncFileService>();
        fileService.Setup(f => f.GetAbsPath(It.IsAny<string>()))
            .Returns((string path) => Path.GetFullPath(Path.IsPathFullyQualified(path) ? path : Path.Combine(SiteRoot, path.TrimStart('/', '\\', '~'))));
        return fileService;
    }

    public static IOptionsMonitor<uSyncAutomateActionsOptions> Options(bool allowCustomFolders = false)
        => Mock.Of<IOptionsMonitor<uSyncAutomateActionsOptions>>(o => o.CurrentValue == new uSyncAutomateActionsOptions { AllowCustomFolders = allowCustomFolders });

    public static uSyncRunner Create(
        ISyncActionService actionService,
        ISyncEventService eventService,
        ISyncConfigService configService,
        IuSyncOperationGate? gate = null,
        bool allowCustomFolders = false)
        => new(actionService, eventService, configService, FileService().Object, gate ?? new uSyncOperationGate(), Options(allowCustomFolders), NullLogger<uSyncRunner>.Instance);
}
