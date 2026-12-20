using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace FolderPopup.Presentation;

/// <summary>Ячейка попапа. Для программ экранного доступа это элемент списка, который можно «нажать».</summary>
public sealed class CellBorder : Border
{
    public Action? Activate { get; set; }
    protected override AutomationPeer OnCreateAutomationPeer() => new CellPeer(this);

    sealed class CellPeer : FrameworkElementAutomationPeer, IInvokeProvider
    {
        readonly CellBorder _c;
        public CellPeer(CellBorder c) : base(c) { _c = c; }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        protected override string GetClassNameCore() => "PopupCell";
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);
        public void Invoke() => _c.Dispatcher.BeginInvoke(new Action(() => _c.Activate?.Invoke()));
    }
}
