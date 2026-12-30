using GameFlowStudio.Contracts.Nodes;
using GameFlowStudio.Desktop.ViewModels;

namespace GameFlowStudio.Desktop.Services;

internal static class NodeCatalog
{
    public static IReadOnlyList<ToolboxItem> Items { get; } =
    [
        new(NodeTypes.ColorCondition, "色判断", "逻辑类", "\uE790"),
        new(NodeTypes.ImageCondition, "图判断", "逻辑类", "\uE8B9"),
        new(NodeTypes.OcrCondition, "文本判断", "逻辑类", "\uE8D2"),
        new(NodeTypes.Jump, "跳转", "逻辑类", "\uE8AB"),
        new(NodeTypes.Start, "开始", "基础类", "\uE768"),
        new(NodeTypes.End, "结束", "基础类", "\uE71A"),
        new(NodeTypes.Wait, "等待", "基础类", "\uE823"),
        new(NodeTypes.KeyPress, "键盘按键", "键盘", "\uE765"),
        new(NodeTypes.TextInput, "输入文本", "键盘", "\uE70F"),
        new(NodeTypes.MouseClick, "点击", "鼠标操作", "\uE7C9"),
        new(NodeTypes.MouseDrag, "鼠标拖动", "鼠标操作", "\uE8AD"),
        new(NodeTypes.MouseScroll, "鼠标滑动", "鼠标操作", "\uE7FD"),
        new(NodeTypes.RunProgram, "启动程序", "窗口与程序", "\uE8A7"),
        new(NodeTypes.CloseProgram, "关闭程序", "窗口与程序", "\uE8BB"),
        new(NodeTypes.MinimizeWindow, "最小化窗口", "窗口与程序", "\uE921"),
        new(NodeTypes.ArrangeWindows, "窗口整理", "窗口与程序", "\uE8A9"),
        new(NodeTypes.SetWindowResolution, "设置窗口分辨率", "窗口与程序", "\uE740"),
    ];

    public static IReadOnlyList<ToolboxGroup> Groups { get; } =
    [
        CreateGroup("逻辑类"),
        CreateGroup("基础类"),
        CreateGroup("键盘"),
        CreateGroup("鼠标操作"),
        CreateGroup("窗口与程序")
    ];

    private static ToolboxGroup CreateGroup(string category) =>
        new(category, Items.Where(item => item.Category == category).ToArray());
}
