using AgentHarness.Chat.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.WorkspaceState;

internal sealed class PaneLayout(MainWindow window)
{
    private ChatLayout _layout = ChatLayout.ForWidth(1400);

    private bool _navOpen = true;

    private bool _inspectorOpen = true;

    internal void Resize(double width)
    {
        var next = ChatLayout.ForWidth(width);

        if (next.SidebarOverlay != _layout.SidebarOverlay)
        {
            _navOpen = !next.SidebarOverlay;
        }

        if (next.InspectorOverlay != _layout.InspectorOverlay)
        {
            _inspectorOpen = !next.InspectorOverlay;
        }

        _layout = next;

        Apply();
    }

    internal void OpenNavigation()
    {
        _navOpen = true;

        if (_layout.SidebarOverlay)
        {
            _inspectorOpen = false;
        }

        Apply();
    }

    internal void ToggleNavigation()
    {
        _navOpen = !_navOpen;

        if (_navOpen && _layout.SidebarOverlay)
        {
            _inspectorOpen = false;
        }

        Apply();
    }

    internal void ToggleInspector()
    {
        _inspectorOpen = !_inspectorOpen;

        if (_inspectorOpen && _layout.InspectorOverlay)
        {
            _navOpen = false;
        }

        Apply();
    }

    internal void CloseOverlays()
    {
        if (_layout.SidebarOverlay)
        {
            _navOpen = false;
        }

        if (_layout.InspectorOverlay)
        {
            _inspectorOpen = false;
        }

        Apply();
    }

    internal void Apply()
    {
        bool showNav = _navOpen && !_layout.SidebarOverlay;

        window.NavColumn.Width = new GridLength(showNav ? _layout.SidebarWidth : 0);

        bool showInspector = _inspectorOpen && !_layout.InspectorOverlay;

        window.InspectorColumn.Width = new GridLength(showInspector ? _layout.InspectorWidth : 0);

        Place(window.Navigation, _navOpen, _layout.SidebarOverlay, _layout.SidebarWidth, false);

        Place(window.InspectorPane, _inspectorOpen && window.ProjectHome.Visibility != Visibility.Visible, _layout.InspectorOverlay, _layout.InspectorWidth, true);
    }

    private static void Place(FrameworkElement pane, bool open, bool overlay, double width, bool right)
    {
        pane.Visibility = open ? Visibility.Visible : Visibility.Collapsed;

        int column = 0;

        if (right && !overlay)
        {
            column = 2;
        }

        Grid.SetColumn(pane, column);

        Grid.SetColumnSpan(pane, overlay ? 3 : 1);

        double paneWidth = double.NaN;

        if (overlay)
        {
            paneWidth = width;
        }

        pane.Width = paneWidth;

        pane.HorizontalAlignment = Alignment(overlay, right);

        int zIndex = overlay ? 10 : 0;

        Canvas.SetZIndex(pane, zIndex);
    }

    private static HorizontalAlignment Alignment(bool overlay, bool right)
    {
        if (!overlay)
        {
            return HorizontalAlignment.Stretch;
        }

        var alignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;

        return alignment;
    }
}
