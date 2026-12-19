using Jumoo.Processing.Core.Processing.Interfaces;
using uSync.Automate.Actions.Complete.Actions.Models;

namespace uSync.Automate.Actions.Complete.Processing;

/// <summary>
/// Runs a uSync.Complete Jumoo-processing pipeline (publisher push/pull, restore point) to
/// completion, blocking the caller for as long as the pipeline takes.
/// </summary>
public interface IProcessingRunner
{
    /// <summary>Runs the pipeline as <paramref name="userKey"/>, normally the workspace's service account, so uSync.Complete checks that user's permissions.</summary>
    Task<CompleteRunOutput> RunAsync(string pipelineAlias, string strategyAlias, IProcessingOptions options, Guid? userKey, int maxWaitSeconds, CancellationToken cancellationToken);
}
