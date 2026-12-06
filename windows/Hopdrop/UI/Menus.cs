using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>Pop-out menus in the design's style, as light-dismiss flyouts.</summary>
public static class Menus
{
    /// <summary>A flyout that draws nothing itself: the content is a themed card.</summary>
    public static Flyout Flyout(UIElement content, FlyoutPlacementMode placement = FlyoutPlacementMode.BottomEdgeAlignedRight)
    {
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Ui.Clear));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(0)));
        style.Setters.Add(new Setter(FlyoutPresenter.IsDefaultShadowEnabledProperty, false));
        style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0.0));
        style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 1000.0));
        style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0.0));
        style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 1000.0));
        style.Setters.Add(new Setter(ScrollViewer.VerticalScrollModeProperty, ScrollMode.Disabled));
        style.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
        return new Flyout
        {
            Content = content,
            Placement = placement,
            FlyoutPresenterStyle = style,
            ShouldConstrainToRootBounds = false,
            AreOpenCloseAnimationsEnabled = true,
        };
    }

    /// <summary>The menu card: S.rowMenu / menuBase. Leaves room around itself for the shadow.</summary>
    public static FrameworkElement Card(Theme th, UIElement content, double width, double? maxHeight = null)
    {
        UIElement inner = content;
        if (maxHeight is { } mh)
            inner = new ScrollViewer { Content = content, MaxHeight = mh, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var s = new Surface { Width = width, Padding = new Thickness(4), Content = inner };
        Shadow[] shadows = [.. th.BtnShadow.Where(x => x.Blur == 0 && !x.Inset), new Shadow(0, 12, 28, 0, Color.FromArgb(56, 0, 0, 0), false)];
        s.Look(th.Pill ? 16 : Math.Min(th.Radius, 10), Ui.CardFill(th, popover: true), th.SoftCardBorder, shadows);
        return new Border { Padding = new Thickness(10, 6, 14, 18), Child = s };
    }

    /// <summary>One choice in a menu: a check mark when chosen, an optional × to forget it.</summary>
    public static FrameworkElement Item(Theme th, string label, bool selected, Action pick, string? tip = null, Action? remove = null,
        string? removeName = null)
    {
        var mark = Ui.Text(selected ? L.T("✓") : "", 12.5, th.Text, FontWeights.Bold);
        mark.Width = 14;
        var text = Ui.Text(label, 12.5, th.Text, selected ? FontWeights.Bold : FontWeights.Medium);
        var row = Ui.HStack(6, mark, text);
        row.Padding = new Thickness(6, 0, 10, 0);
        row.Height = 30;
        var radius = th.Pill ? 12 : Math.Min(th.Ctrl, 6);
        var b = Ui.Row(row, pick, selected ? th.Soft : th.Field.Opaque(), radius, label, selected ? th.Soft : null);
        if (tip is not null) ToolTipService.SetToolTip(b, tip);
        if (remove is null) return b;
        var x = Ui.Row(Ui.Center(Ui.Text("×", 15, th.Muted)), remove, th.Track, 6, removeName ?? L.T("Remove"));
        x.Width = 24;
        x.Height = 24;
        x.Opacity = 0;
        var g = new Grid { ColumnSpacing = 2 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(b);
        Grid.SetColumn(x, 1);
        g.Children.Add(x);
        // ".hd-row:hover .hd-x": the × shows while the row is under the pointer.
        g.PointerEntered += (_, _) => x.Opacity = 1;
        g.PointerExited += (_, _) => x.Opacity = 0;
        x.GotFocus += (_, _) => x.Opacity = 1;
        ToolTipService.SetToolTip(x, L.T("Remove from recent folders"));
        return g;
    }

    /// <summary>A plain action row in a menu.</summary>
    public static FrameworkElement Action(Theme th, string label, Action run, bool danger = false)
    {
        var t = Ui.Text(label, 12.5, danger ? th.WarnFg : th.Text);
        t.Margin = new Thickness(10, 0, 10, 0);
        var b = Ui.Row(new Grid { Height = 30, Children = { t } }, run, th.Field.Opaque(), 6, label);
        return b;
    }

    /// <summary>The folder button and its menu: recent folders, × to forget one, Choose another folder….</summary>
    public static Button FolderPicker(Store s, Theme th, string label, string tip, string aria, double width,
        IEnumerable<(string Label, string Tip, bool Selected, Action Pick, SavedFolder? Removable)> items, Action choose)
    {
        var icon = Ui.Icon(Icons.Folder, 16, th.Text, 1.3, fill: th.C2);
        var chev = Ui.Icon(Icons.Chevron, 14, th.Text, 2.2);
        chev.Opacity = 0.6;
        var name = Ui.Text(label, 13, th.Text, FontWeights.SemiBold);
        var g = new Grid { ColumnSpacing = 7 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(icon);
        Grid.SetColumn(name, 1);
        g.Children.Add(name);
        Grid.SetColumn(chev, 2);
        g.Children.Add(chev);
        var surface = new Surface { Height = 32, Width = width, Padding = new Thickness(th.Pill ? 12 : 8, 0, 10, 0), Content = g };
        surface.Look(Math.Min(th.Ctrl, 16), th.Card, th.SoftBtnBorder, th.BtnShadow);
        var button = Ui.Bare(surface, () => { }, aria, tip);
        Ui.Hover(button, surface, th.Card, th.Soft, lift: true);

        var list = new StackPanel();
        Flyout? flyout = null;
        foreach (var (l, t, sel, pick, removable) in items)
        {
            list.Children.Add(Item(th, l, sel, () => { flyout?.Hide(); s.Do(pick); }, t,
                removable is { } f ? () => { flyout?.Hide(); s.Do(() => s.ForgetFolder(f)); } : null, L.F("Remove %@ from recent folders", l)));
        }
        list.Children.Add(Ui.Divider(th));
        list.Children.Add(Action(th, L.T("Choose another folder…"), () => { flyout?.Hide(); s.Do(choose); }));
        flyout = Flyout(Card(th, list, 230));
        button.Flyout = flyout;
        return button;
    }
}
