using GameFlowStudio.Contracts.Enums;
using GameFlowStudio.Contracts.Results;
using GameFlowStudio.Contracts.Services;
using GameFlowStudio.Contracts.States;

namespace GameFlowStudio.Workflow.Detectors;

public sealed class DetectorEvaluator(
    IStateDetectorService detectorService,
    IDesktopCaptureService capture,
    IImageTemplateProvider? images = null,
    IWindowAutomationService? windows = null,
    IWindowCaptureService? windowCapture = null) : IDetectorEvaluator
{
    public async Task<DetectorEvaluationResult> EvaluateAsync(
        DetectorDefinition detector,
        IReadOnlyList<nint> windowHandles,
        ScriptInteractionMode scriptInteractionMode,
        IAssetResolver? assets,
        CancellationToken cancellationToken)
    {
        var context = new DetectorEvaluationContext
        {
            Capture = capture,
            WindowCapture = windowCapture,
            Images = images,
            Assets = assets,
            Windows = windows,
            WindowHandles = windowHandles,
            ScriptInteractionMode = scriptInteractionMode
        };
        return await detectorService.EvaluateAsync(detector, context, cancellationToken).ConfigureAwait(false);
    }
}
