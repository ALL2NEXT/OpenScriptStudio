using GameFlowStudio.Contracts.Projects;
using GameFlowStudio.Contracts.Results;
using GameFlowStudio.Contracts.Services;

namespace GameFlowStudio.Workflow.Validation;

/// <summary>对冻结的执行快照执行运行前验证，不参与项目保存校验。</summary>
public sealed class WorkflowValidator : IWorkflowValidator
{
    private readonly IReadOnlyList<IWorkflowValidationRule> _rules;

    public WorkflowValidator()
    {
        var parameterValidator = new NodeParameterValidator();
        _rules =
        [
            new ProjectStructureRule(parameterValidator),
            new EdgeReferenceRule(),
            new NodeConnectionRule(),
            new GraphTopologyRule(),
            new JumpTargetRule(),
            new StateConfigurationRule()
        ];
    }

    internal WorkflowValidator(IEnumerable<IWorkflowValidationRule> rules) => _rules = rules.ToList();

    public WorkflowValidationResult Validate(ExecutionSnapshot snapshot, string startScriptId)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var result = new WorkflowValidationResult();
        var startScript = snapshot.FindScript(startScriptId);
        if (startScript is null)
        {
            result.Add("active_script", $"起始脚本不存在：{startScriptId}。");
            return result;
        }
        var context = new WorkflowValidationContext(snapshot, startScript);
        foreach (var rule in _rules) rule.Validate(context, result);
        return result;
    }
}
