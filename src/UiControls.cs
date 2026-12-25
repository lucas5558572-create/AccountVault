using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;

namespace AccountVault
{
    /// <summary>AccountVault 的深蓝 / 青绿配色与控件样式。全部样式用代码构建，避免依赖外部主题。</summary>
    public static class Theme
    {
        public const string BackgroundHex = "#0A1122";
        public const string SidebarHex = "#0C162B";
        public const string PanelHex = "#111C33";
        public const string PanelAltHex = "#17243E";
        public const string InputHex = "#0D172B";
        public const string HoverHex = "#213253";
        public const string BorderHex = "#243553";
        public const string BorderLightHex = "#344A6F";
        public const string TextHex = "#F2F7FF";
        public const string SecondaryHex = "#B5C4DB";
        public const string MutedHex = "#7F93B0";
        public const string AccentHex = "#6CF0C5";
        public const string AccentDarkHex = "#0E7A63";
        public const string AccentInkHex = "#06251E";
        public const string AccentDimHex = "#173D3C";
        public const string InfoHex = "#66B9FF";
        public const string WarningHex = "#FFC46C";
        public const string WarningDimHex = "#3C3224";
        public const string DangerHex = "#FF8299";
        public const string DangerDimHex = "#3B2435";
        public const string PurpleHex = "#B7A4FF";
        public const string PurpleDimHex = "#2D2A4D";
        public const string SuccessDimHex = "#153B36";

        public static readonly FontFamily Font = new FontFamily("Microsoft YaHei UI");
        public static readonly FontFamily Mono = new FontFamily("Consolas");
        public static readonly FontFamily BrandFont = new FontFamily("Segoe UI Semibold, Microsoft YaHei UI");

        public static readonly SolidColorBrush Bg = Frozen(BackgroundHex);
        public static readonly SolidColorBrush Sidebar = Frozen(SidebarHex);
        public static readonly SolidColorBrush Panel = Frozen(PanelHex);
        public static readonly SolidColorBrush PanelAlt = Frozen(PanelAltHex);
        public static readonly SolidColorBrush Input = Frozen(InputHex);
        public static readonly SolidColorBrush Hover = Frozen(HoverHex);
        public static readonly SolidColorBrush Border = Frozen(BorderHex);
        public static readonly SolidColorBrush BorderLight = Frozen(BorderLightHex);
        public static readonly SolidColorBrush Text = Frozen(TextHex);
        public static readonly SolidColorBrush Secondary = Frozen(SecondaryHex);
        public static readonly SolidColorBrush Muted = Frozen(MutedHex);
        public static readonly SolidColorBrush Accent = Frozen(AccentHex);
        public static readonly SolidColorBrush AccentDark = Frozen(AccentDarkHex);
        public static readonly SolidColorBrush AccentInk = Frozen(AccentInkHex);
        public static readonly SolidColorBrush AccentDim = Frozen(AccentDimHex);
        public static readonly SolidColorBrush Info = Frozen(InfoHex);
        public static readonly SolidColorBrush Warning = Frozen(WarningHex);
        public static readonly SolidColorBrush WarningDim = Frozen(WarningDimHex);
        public static readonly SolidColorBrush Danger = Frozen(DangerHex);
        public static readonly SolidColorBrush DangerDim = Frozen(DangerDimHex);
        public static readonly SolidColorBrush Purple = Frozen(PurpleHex);
        public static readonly SolidColorBrush PurpleDim = Frozen(PurpleDimHex);
        public static readonly SolidColorBrush SuccessDim = Frozen(SuccessDimHex);

        public static readonly Style PrimaryButton = BuildButtonStyle("primary");
        public static readonly Style SecondaryButton = BuildButtonStyle("secondary");
        public static readonly Style GhostButton = BuildButtonStyle("ghost");
        public static readonly Style DangerButton = BuildButtonStyle("danger");
        public static readonly Style LinkButton = BuildButtonStyle("link");
        public static readonly Style TextBoxStyle = BuildTextBoxStyle();
        public static readonly Style PasswordStyle = BuildPasswordBoxStyle();
        public static readonly Style CheckBoxStyle = BuildCheckBoxStyle();
        public static readonly Style MenuStyle = BuildContextMenuStyle();
        public static readonly Style MenuItemStyle = BuildMenuItemStyle();
        public static readonly Style ToolTipStyle = BuildToolTipStyle();

        public static SolidColorBrush Frozen(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        public static SolidColorBrush Alpha(string hex, byte alpha)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            brush.Freeze();
            return brush;
        }

        public static Style ButtonStyle(string kind)
        {
            if (kind == "primary") return PrimaryButton;
            if (kind == "danger") return DangerButton;
            if (kind == "ghost") return GhostButton;
            if (kind == "link") return LinkButton;
            return SecondaryButton;
        }

        private static void AddSetter(Style style, DependencyProperty property, object value)
        {
            style.Setters.Add(new Setter(property, value));
        }

        private static Style BuildButtonStyle(string kind)
        {
            string bgHex, hoverHex, pressedHex, fgHex, borderHex;
            bool bold = true;
            if (kind == "primary")
            {
                bgHex = AccentHex; hoverHex = "#8BF7D8"; pressedHex = "#4ED9AD";
                fgHex = AccentInkHex; borderHex = AccentHex;
            }
            else if (kind == "danger")
            {
                bgHex = DangerDimHex; hoverHex = "#4F2C42"; pressedHex = "#66364F";
                fgHex = DangerHex; borderHex = "#5C374E";
            }
            else if (kind == "ghost")
            {
                bgHex = "#000000"; hoverHex = HoverHex; pressedHex = BorderHex;
                fgHex = TextHex; borderHex = "#000000";
            }
            else if (kind == "link")
            {
                bgHex = "#000000"; hoverHex = AccentDimHex; pressedHex = AccentDimHex;
                fgHex = AccentHex; borderHex = "#000000"; bold = false;
            }
            else
            {
                bgHex = PanelAltHex; hoverHex = "#21375B"; pressedHex = "#2A426B";
                fgHex = TextHex; borderHex = BorderLightHex;
            }

            Style s = new Style(typeof(Button));
            AddSetter(s, Control.BackgroundProperty, Frozen(bgHex));
            AddSetter(s, Control.ForegroundProperty, Frozen(fgHex));
            AddSetter(s, Control.BorderBrushProperty, Frozen(borderHex));
            AddSetter(s, Control.BorderThicknessProperty, new Thickness(1));
            AddSetter(s, Control.PaddingProperty, new Thickness(16, 0, 16, 0));
            AddSetter(s, Control.HeightProperty, 38.0);
            AddSetter(s, Control.FontFamilyProperty, Font);
            AddSetter(s, Control.FontSizeProperty, 13.0);
            AddSetter(s, Control.FontWeightProperty, bold ? FontWeights.SemiBold : FontWeights.Normal);
            AddSetter(s, Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center);
            AddSetter(s, Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            AddSetter(s, FrameworkElement.CursorProperty, Cursors.Hand);
            AddSetter(s, FrameworkElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "buttonBorder";
            border.SetValue(System.Windows.Controls.Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(System.Windows.Controls.Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(System.Windows.Controls.Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(8));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            border.AppendChild(presenter);
            ControlTemplate template = new ControlTemplate(typeof(Button));
            template.VisualTree = border;
            AddSetter(s, Control.TemplateProperty, template);

            StyleTrigger(s, UIElement.IsMouseOverProperty, Frozen(hoverHex));
            StyleTrigger(s, ButtonBase.IsPressedProperty, Frozen(pressedHex));
            AddDisabledTrigger(s, 0.42);
            return s;
        }

        private static void StyleTrigger(Style style, DependencyProperty property, Brush brush)
        {
            Trigger trigger = new Trigger();
            trigger.Property = property;
            trigger.Value = true;
            if (brush != null) trigger.Setters.Add(new Setter(Control.BackgroundProperty, brush));
            style.Triggers.Add(trigger);
        }

        private static void AddDisabledTrigger(Style style, double opacity)
        {
            Trigger trigger = new Trigger();
            trigger.Property = UIElement.IsEnabledProperty;
            trigger.Value = false;
            trigger.Setters.Add(new Setter(UIElement.OpacityProperty, opacity));
            style.Triggers.Add(trigger);
        }

        private static Style BuildInputStyle()
        {
            Style s = new Style(typeof(TextBox));
            FillInputStyle(s);
            return s;
        }

        private static void FillInputStyle(Style s)
        {
            AddSetter(s, Control.BackgroundProperty, Input);
            AddSetter(s, Control.ForegroundProperty, Text);
            AddSetter(s, Control.BorderBrushProperty, BorderLight);
            AddSetter(s, Control.BorderThicknessProperty, new Thickness(1));
            AddSetter(s, Control.PaddingProperty, new Thickness(11, 10, 11, 10));
            AddSetter(s, Control.FontFamilyProperty, Font);
            AddSetter(s, Control.FontSizeProperty, 13.0);
            AddSetter(s, Control.MinHeightProperty, 38.0);
            AddSetter(s, Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            AddSetter(s, TextBox.CaretBrushProperty, Accent);
            AddSetter(s, TextBox.SelectionBrushProperty, Alpha("#66B9FF", 105));
            AddSetter(s, TextBox.SelectionTextBrushProperty, Text);
            AddSetter(s, FrameworkElement.CursorProperty, Cursors.IBeam);

            FrameworkElementFactory host = new FrameworkElementFactory(typeof(ScrollViewer));
            host.Name = "PART_ContentHost";
            host.SetValue(ScrollViewer.FocusableProperty, false);
            host.SetValue(Control.PaddingProperty, new Thickness(0));
            host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "inputBorder";
            border.SetValue(System.Windows.Controls.Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(System.Windows.Controls.Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(System.Windows.Controls.Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(8));
            border.AppendChild(host);
            ControlTemplate template = new ControlTemplate(typeof(TextBox));
            template.VisualTree = border;
            AddSetter(s, Control.TemplateProperty, template);

            Trigger focus = new Trigger();
            focus.Property = UIElement.IsKeyboardFocusedProperty;
            focus.Value = true;
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
            s.Triggers.Add(focus);
            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            s.Triggers.Add(disabled);
        }

        private static Style BuildTextBoxStyle()
        {
            return BuildInputStyle();
        }

        private static Style BuildPasswordBoxStyle()
        {
            Style s = new Style(typeof(PasswordBox));
            AddSetter(s, Control.BackgroundProperty, Input);
            AddSetter(s, Control.ForegroundProperty, Text);
            AddSetter(s, Control.BorderBrushProperty, BorderLight);
            AddSetter(s, Control.BorderThicknessProperty, new Thickness(1));
            AddSetter(s, Control.PaddingProperty, new Thickness(11, 10, 11, 10));
            AddSetter(s, Control.FontFamilyProperty, Font);
            AddSetter(s, Control.FontSizeProperty, 14.0);
            AddSetter(s, Control.MinHeightProperty, 38.0);
            AddSetter(s, Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            AddSetter(s, PasswordBox.CaretBrushProperty, Accent);
            AddSetter(s, PasswordBox.SelectionBrushProperty, Alpha("#66B9FF", 105));
            AddSetter(s, PasswordBox.SelectionTextBrushProperty, Text);
            AddSetter(s, FrameworkElement.CursorProperty, Cursors.IBeam);

            FrameworkElementFactory host = new FrameworkElementFactory(typeof(ScrollViewer));
            host.Name = "PART_ContentHost";
            host.SetValue(ScrollViewer.FocusableProperty, false);
            host.SetValue(Control.PaddingProperty, new Thickness(0));
            host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "passwordBorder";
            border.SetValue(System.Windows.Controls.Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(System.Windows.Controls.Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(System.Windows.Controls.Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(8));
            border.AppendChild(host);
            ControlTemplate template = new ControlTemplate(typeof(PasswordBox));
            template.VisualTree = border;
            AddSetter(s, Control.TemplateProperty, template);

            Trigger focus = new Trigger();
            focus.Property = UIElement.IsKeyboardFocusedProperty;
            focus.Value = true;
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
            s.Triggers.Add(focus);
            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            s.Triggers.Add(disabled);
            return s;
        }

        private static Style BuildCheckBoxStyle()
        {
            Style s = new Style(typeof(CheckBox));
            AddSetter(s, Control.ForegroundProperty, Text);
            AddSetter(s, Control.FontFamilyProperty, Font);
            AddSetter(s, Control.FontSizeProperty, 13.0);
            AddSetter(s, Control.BackgroundProperty, Brushes.Transparent);
            AddSetter(s, FrameworkElement.CursorProperty, Cursors.Hand);

            FrameworkElementFactory root = new FrameworkElementFactory(typeof(StackPanel));
            root.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            root.SetValue(System.Windows.Controls.Panel.BackgroundProperty, Brushes.Transparent);
            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border));
            box.Name = "checkBox";
            box.SetValue(FrameworkElement.WidthProperty, 18.0);
            box.SetValue(FrameworkElement.HeightProperty, 18.0);
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(4));
            box.SetValue(System.Windows.Controls.Border.BackgroundProperty, Input);
            box.SetValue(System.Windows.Controls.Border.BorderBrushProperty, BorderLight);
            box.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new Thickness(1.5));
            FrameworkElementFactory tick = new FrameworkElementFactory(typeof(TextBlock));
            tick.Name = "checkTick";
            tick.SetValue(TextBlock.TextProperty, "✓");
            tick.SetValue(TextBlock.ForegroundProperty, AccentInk);
            tick.SetValue(TextBlock.FontSizeProperty, 12.0);
            tick.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            tick.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tick.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            tick.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            box.AppendChild(tick);
            root.AppendChild(box);
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            root.AppendChild(content);
            ControlTemplate template = new ControlTemplate(typeof(CheckBox));
            template.VisualTree = root;
            Trigger checkedTrigger = new Trigger();
            checkedTrigger.Property = ToggleButton.IsCheckedProperty;
            checkedTrigger.Value = true;
            SetTemplateSetter(checkedTrigger, System.Windows.Controls.Border.BackgroundProperty, Accent, "checkBox");
            SetTemplateSetter(checkedTrigger, System.Windows.Controls.Border.BorderBrushProperty, Accent, "checkBox");
            SetTemplateSetter(checkedTrigger, UIElement.VisibilityProperty, Visibility.Visible, "checkTick");
            template.Triggers.Add(checkedTrigger);
            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            SetTemplateSetter(hover, System.Windows.Controls.Border.BorderBrushProperty, Accent, "checkBox");
            template.Triggers.Add(hover);
            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            template.Triggers.Add(disabled);
            AddSetter(s, Control.TemplateProperty, template);
            return s;
        }

        private static void SetTemplateSetter(Trigger trigger, DependencyProperty property, object value, string targetName)
        {
            Setter setter = new Setter(property, value);
            setter.TargetName = targetName;
            trigger.Setters.Add(setter);
        }

        private static Style BuildContextMenuStyle()
        {
            Style s = new Style(typeof(ContextMenu));
            AddSetter(s, Control.BackgroundProperty, PanelAlt);
            AddSetter(s, Control.ForegroundProperty, Text);
            AddSetter(s, Control.BorderBrushProperty, BorderLight);
            AddSetter(s, Control.BorderThicknessProperty, new Thickness(1));
            AddSetter(s, Control.PaddingProperty, new Thickness(6));
            AddSetter(s, Control.FontFamilyProperty, Font);
            AddSetter(s, Control.FontSizeProperty, 13.0);
            AddSetter(s, FrameworkElement.MinWidthProperty, 168.0);

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(System.Windows.Controls.Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(System.Windows.Controls.Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(System.Windows.Controls.Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(10));
            border.SetValue(FrameworkElement.SnapsToDevicePixelsProperty, true);
            FrameworkElementFactory items = new FrameworkElementFactory(typeof(ItemsPresenter));
            border.AppendChild(items);
            ControlTemplate template = new ControlTemplate(typeof(ContextMenu));
            template.VisualTree = border;
            AddSetter(s, Control.TemplateProperty, template);
            return s;
        }

        private static Style BuildMenuItemStyle()
        {
            Style s = new Style(typeof(MenuItem));
            AddSetter(s, Control.ForegroundProperty, Text);
            AddSetter(s, Control.FontFamilyProperty, Font);
            AddSetter(s, Control.FontSizeProperty, 13.0);
            AddSetter(s, Control.PaddingProperty, new Thickness(12, 8, 12, 8));
            AddSetter(s, Control.BackgroundProperty, Brushes.Transparent);
            AddSetter(s, FrameworkElement.CursorProperty, Cursors.Hand);

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "menuItemBorder";
            border.SetValue(System.Windows.Controls.Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(System.Windows.Controls.Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(6));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(HeaderedItemsControl.HeaderProperty));
            content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            ControlTemplate template = new ControlTemplate(typeof(MenuItem));
            template.VisualTree = border;
            Trigger hover = new Trigger();
            hover.Property = MenuItem.IsHighlightedProperty;
            hover.Value = true;
            SetTemplateSetter(hover, System.Windows.Controls.Border.BackgroundProperty, Hover, "menuItemBorder");
            template.Triggers.Add(hover);
            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
            template.Triggers.Add(disabled);
            AddSetter(s, Control.TemplateProperty, template);
            return s;
        }

        private static Style BuildToolTipStyle()
        {
            Style s = new Style(typeof(ToolTip));
            AddSetter(s, Control.BackgroundProperty, PanelAlt);
            AddSetter(s, Control.ForegroundProperty, Text);
            AddSetter(s, Control.BorderBrushProperty, BorderLight);
            AddSetter(s, Control.BorderThicknessProperty, new Thickness(1));
            AddSetter(s, Control.PaddingProperty, new Thickness(10, 6, 10, 6));
            AddSetter(s, Control.FontFamilyProperty, Font);
            AddSetter(s, Control.FontSizeProperty, 12.0);
            return s;
        }
    }

    public class Choice
    {
        public string Key { get; set; }
        public string Label { get; set; }

        public Choice(string key, string label)
        {
            Key = key;
            Label = label;
        }

        public Choice()
        {
            Key = "";
            Label = "";
        }
    }

    /// <summary>代码构建 UI 的小工具，保持整个应用的外观一致。</summary>
    public static class Ui
    {
        public static Thickness Pad(double left, double top, double right, double bottom)
        {
            return new Thickness(left, top, right, bottom);
        }

        public static TextBlock Text(string text, double size, Brush brush, bool bold)
        {
            TextBlock block = new TextBlock();
            block.Text = text;
            block.FontSize = size;
            block.Foreground = brush;
            block.FontFamily = Theme.Font;
            block.TextWrapping = TextWrapping.Wrap;
            block.VerticalAlignment = VerticalAlignment.Center;
            if (bold) block.FontWeight = FontWeights.SemiBold;
            return block;
        }

        public static TextBlock Text(string text, double size, Brush brush)
        {
            return Text(text, size, brush, false);
        }

        public static Button Button(string text, string kind, RoutedEventHandler click)
        {
            Button button = new Button();
            button.Content = text;
            button.Style = Theme.ButtonStyle(kind);
            if (click != null) button.Click += click;
            return button;
        }

        public static Button Button(string text, string kind, double height, double fontSize, RoutedEventHandler click)
        {
            Button button = Button(text, kind, click);
            button.Height = height;
            button.FontSize = fontSize;
            return button;
        }

        public static Button SmallButton(string text, string kind, RoutedEventHandler click)
        {
            Button button = Button(text, kind, click);
            button.Height = 30;
            button.FontSize = 12;
            button.Padding = new Thickness(10, 0, 10, 0);
            return button;
        }

        public static Button IconButton(string glyph, string tooltip, RoutedEventHandler click)
        {
            Button button = Button(glyph, "ghost", click);
            button.Width = 30;
            button.Height = 30;
            button.Padding = new Thickness(0);
            button.FontSize = 15;
            button.ToolTip = tooltip;
            return button;
        }

        public static StackPanel VStack(double spacing, params UIElement[] children)
        {
            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Vertical;
            for (int i = 0; i < children.Length; i++) AppendSpaced(panel, children[i], i == 0 ? 0 : spacing);
            return panel;
        }

        public static StackPanel HStack(double spacing, params UIElement[] children)
        {
            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Horizontal;
            for (int i = 0; i < children.Length; i++) AppendSpaced(panel, children[i], i == 0 ? 0 : spacing);
            return panel;
        }

        public static Grid Columns(params UIElement[] children)
        {
            Grid grid = new Grid();
            for (int i = 0; i < children.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                FrameworkElement element = children[i] as FrameworkElement;
                if (element != null)
                {
                    Thickness old = element.Margin;
                    element.Margin = new Thickness(old.Left, old.Top, old.Right + (i < children.Length - 1 ? 14 : 0), old.Bottom);
                }
                Grid.SetColumn(children[i], i);
                grid.Children.Add(children[i]);
            }
            return grid;
        }

        private static void AppendSpaced(Panel panel, UIElement child, double space)
        {
            FrameworkElement element = child as FrameworkElement;
            if (element != null && space > 0)
            {
                StackPanel stack = panel as StackPanel;
                bool horizontal = stack != null && stack.Orientation == Orientation.Horizontal;
                Thickness existing = element.Margin;
                element.Margin = new Thickness(existing.Left + (horizontal ? space : 0),
                    existing.Top + (horizontal ? 0 : space),
                    existing.Right, existing.Bottom);
            }
            panel.Children.Add(child);
        }

        public static Border Card(UIElement child)
        {
            return Card(child, 18, "panel");
        }

        public static Border Card(UIElement child, double padding, string kind)
        {
            Border border = new Border();
            border.Background = kind == "alt" ? Theme.PanelAlt : Theme.Panel;
            border.BorderBrush = Theme.Border;
            border.BorderThickness = new Thickness(1);
            border.CornerRadius = new CornerRadius(14);
            border.Padding = new Thickness(padding);
            border.Child = child;
            return border;
        }

        public static Border Chip(string text, Brush foreground, Brush background)
        {
            Border chip = new Border();
            chip.Background = background;
            chip.CornerRadius = new CornerRadius(10);
            chip.Padding = new Thickness(8, 3, 8, 3);
            chip.Margin = new Thickness(0, 0, 6, 0);
            chip.VerticalAlignment = VerticalAlignment.Center;
            TextBlock label = Text(text, 11, foreground);
            chip.Child = label;
            return chip;
        }

        public static Border Dot(Brush brush, double size)
        {
            Border dot = new Border();
            dot.Width = size;
            dot.Height = size;
            dot.CornerRadius = new CornerRadius(size / 2);
            dot.Background = brush;
            dot.VerticalAlignment = VerticalAlignment.Center;
            return dot;
        }

        public static Border Divider()
        {
            Border line = new Border();
            line.Height = 1;
            line.Background = Theme.Border;
            line.Margin = new Thickness(0, 2, 0, 2);
            return line;
        }

        public static TextBox TextBox(string hint)
        {
            TextBox box = new TextBox();
            box.Style = Theme.TextBoxStyle;
            box.ToolTip = hint;
            return box;
        }

        public static StackPanel InputField(string label, string hint, out TextBox box)
        {
            box = new TextBox();
            TextBox localBox = (TextBox)box;
            box.Style = Theme.TextBoxStyle;
            // 自定义模板的 Border 会直接裁切内容区：输入框使用自然高度（约 52px），保证 13-14px 单行文字有完整视口；固定 38px 时文字会被截断。
            box.MinHeight = 52;
            TextBlock placeholder = Text(hint, 12, Theme.Muted);
            placeholder.Margin = new Thickness(12, 0, 10, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.IsHitTestVisible = false;
            placeholder.TextWrapping = TextWrapping.NoWrap;
            placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid grid = new Grid();
            grid.Children.Add(box);
            grid.Children.Add(placeholder);
            box.TextChanged += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(localBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            StackPanel field = VStack(6, Text(label, 12, Theme.Secondary), grid);
            box.Tag = placeholder;
            return field;
        }

        public static StackPanel MultilineField(string label, string hint, out TextBox box, double height)
        {
            box = new TextBox();
            TextBox localBox = (TextBox)box;
            box.Style = Theme.TextBoxStyle;
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalContentAlignment = VerticalAlignment.Top;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.Height = height;
            box.Padding = new Thickness(11, 10, 11, 10);
            TextBlock placeholder = Text(hint, 12, Theme.Muted);
            placeholder.Margin = new Thickness(12, 10, 10, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Top;
            placeholder.IsHitTestVisible = false;
            placeholder.TextWrapping = TextWrapping.Wrap;
            Grid grid = new Grid();
            grid.Children.Add(box);
            grid.Children.Add(placeholder);
            box.TextChanged += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(localBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            box.Tag = placeholder;
            return VStack(6, Text(label, 12, Theme.Secondary), grid);
        }

        /// <summary>密码框共用：显示切换仅在本次页面/对话框内生效，不改变密码框的高度与滚动视口。</summary>
        public static StackPanel PasswordField(string label, string hint, out PasswordBox box)
        {
            TextBox unused = null;
            Action<FrameworkElement> unusedReveal = null;
            return PasswordField(label, hint, false, out box, out unused, out unusedReveal);
        }

        public static StackPanel PasswordField(string label, string hint, out PasswordBox box,
            out TextBox plain, out Action<FrameworkElement> initializeReveal)
        {
            return PasswordField(label, hint, true, out box, out plain, out initializeReveal);
        }

        private static StackPanel PasswordField(string label, string hint, bool reveal,
            out PasswordBox box, out TextBox plain, out Action<FrameworkElement> initializeReveal)
        {
            box = new PasswordBox();
            plain = null;
            TextBox inputText = null;
            PasswordBox localBox = (PasswordBox)box;
            box.Style = Theme.PasswordStyle;
            // 自定义模板的 Border 会直接裁切内容区：输入框使用自然高度（约 52px），保证 13-14px 单行文字有完整视口；固定 38px 时文字会被截断。
            box.MinHeight = 52;
            TextBlock placeholder = Text(hint, 12, Theme.Muted);
            placeholder.Margin = new Thickness(12, 0, reveal ? 74 : 10, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.IsHitTestVisible = false;
            placeholder.TextWrapping = TextWrapping.NoWrap;
            placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid grid = new Grid();
            FrameworkElement passwordField = grid;
            grid.Children.Add(box);
            grid.Children.Add(placeholder);
            box.PasswordChanged += delegate
            {
                placeholder.Visibility = localBox.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            box.Tag = placeholder;
            initializeReveal = null;
            if (reveal)
            {
                CapsLockGuard guard = new CapsLockGuard();
                TextBox inputTextLocal = new TextBox();
                inputText = inputTextLocal;
                plain = inputTextLocal;
                inputTextLocal.Style = Theme.TextBoxStyle;
                inputTextLocal.Tag = placeholder;
                inputTextLocal.MinHeight = localBox.MinHeight;
                inputTextLocal.Visibility = Visibility.Collapsed;
                inputTextLocal.FontSize = localBox.FontSize;
                inputTextLocal.Padding = new Thickness(11, 10, 74, 10);
                localBox.Padding = new Thickness(11, 10, 74, 10);
                localBox.Margin = new Thickness(0);
                grid.Children.Add(inputTextLocal);

                Button eye = Ui.SmallButton("\uE7B3", "secondary", null);
                eye.Tag = "passwordReveal";
                eye.Width = 42;
                eye.Height = 34;
                eye.Padding = new Thickness(0);
                eye.FontFamily = new FontFamily("Segoe MDL2 Assets");
                eye.FontSize = 16;
                eye.Margin = new Thickness(0, 0, 7, 0);
                eye.HorizontalAlignment = HorizontalAlignment.Right;
                eye.VerticalAlignment = VerticalAlignment.Center;
                eye.Focusable = false;
                AutomationProperties.SetName(eye, "显示密码");
                ToolTipService.SetShowOnDisabled(eye, true);
                grid.Children.Add(eye);

                Border caps = new Border();
                caps.Background = Theme.WarningDim;
                caps.CornerRadius = new CornerRadius(7);
                caps.Padding = new Thickness(9, 5, 9, 5);
                caps.Margin = new Thickness(0, 4, 0, 0);
                caps.HorizontalAlignment = HorizontalAlignment.Left;
                caps.Visibility = Visibility.Collapsed;
                caps.Tag = "capsLockHint";
                caps.Child = Text("Caps Lock 已开启，请输入小写或先关闭大写锁定。", 11.5, Theme.Warning);
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(caps, 1);
                grid.Children.Add(caps);

                TextBox localText = inputText;
                bool shown = false;
                bool capsOn = false;
                bool tracking = false;
                Action refreshKeyState = null;
                Action refreshEye = null;
                Action<string> updateCaps = null;
                Action swapVisibility = null;
                updateCaps = delegate(string source)
                {
                    caps.Visibility = capsOn ? Visibility.Visible : Visibility.Collapsed;
                };
                refreshEye = delegate
                {
                    eye.Content = shown ? "\uED1A" : "\uE7B3";
                    eye.ToolTip = shown ? "隐藏密码" : "显示密码";
                    AutomationProperties.SetName(eye, shown ? "隐藏密码" : "显示密码");
                    AutomationProperties.SetHelpText(eye, shown ? "密码当前可见，点击隐藏。" : "密码当前隐藏，点击显示。");
                };
                swapVisibility = delegate
                {
                    inputText.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
                    localBox.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
                    localBox.Tag = placeholder;
                    updateCaps(shown ? inputText.Text : localBox.Password);
                };
                initializeReveal = delegate(FrameworkElement hostRoot)
                {
                    hostRoot.Loaded += delegate
                    {
                        if (tracking) return;
                        tracking = true;
                        guard.Attach(hostRoot, delegate
                        {
                            if (tracking) refreshKeyState();
                        });
                        refreshKeyState();
                    };
                    hostRoot.Unloaded += delegate
                    {
                        tracking = false;
                        capsOn = false;
                        updateCaps(shown ? inputText.Text : localBox.Password);
                    };
                    // 隐藏明文前释放焦点；不要保留隐形输入框的键盘草稿。
                    eye.Click += delegate
                    {
                        if (!localBox.IsEnabled) return;
                        bool hadFocus = grid.IsKeyboardFocusWithin;
                        if (!shown)
                        {
                            if (inputText.Text != localBox.Password) inputText.Text = localBox.Password;
                        }
                        else
                        {
                            if (inputText.Text.Length > 0) inputText.Text = "";
                            if (inputText.IsKeyboardFocusWithin) Keyboard.ClearFocus();
                        }
                        shown = !shown;
                        swapVisibility();
                        if (hadFocus)
                        {
                            Control target = shown ? (Control)inputText : localBox;
                            grid.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                            {
                                if (target.IsVisible && target.IsEnabled) target.Focus();
                            }));
                        }
                        refreshEye();
                        refreshKeyState();
                    };
                    localText.TextChanged += delegate
                    {
                        TextBlock mark = localText.Tag as TextBlock;
                        if (mark != null) mark.Visibility = localText.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                        updateCaps(localText.Text);
                    };
                    // 隐藏后丢弃仅在明文框内的草稿；重新显示时再读取主密码框。
                    localBox.PasswordChanged += delegate
                    {
                        placeholder.Visibility = localBox.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                        updateCaps(localBox.Password);
                    };
                    refreshEye();
                    swapVisibility();
                    refreshKeyState = delegate
                    {
                        bool on = guard != null && guard.CurrentlyOn;
                        if (on == capsOn) return;
                        capsOn = on;
                        updateCaps(shown ? inputText.Text : localBox.Password);
                    };
                };
            }
            return VStack(6, Text(label, 12, Theme.Secondary), grid);
        }

        public static void SetText(TextBox box, string value)
        {
            box.Text = value ?? "";
            TextBlock placeholder = box.Tag as TextBlock;
            if (placeholder != null) placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        public static Button ChoiceButton(string prefix, string current, Choice[] choices, Action<string> onChoose)
        {
            return ChoiceButton(prefix, choices, delegate { return current; }, onChoose);
        }

        /// <summary>用深色菜单做下拉选择；每次打开菜单时读取最新值，并在选择后更新按钮文案。</summary>
        public static Button ChoiceButton(string prefix, Choice[] choices, Func<string> getCurrent, Action<string> onChoose)
        {
            Button button = SmallButton("", "secondary", null);
            button.FontWeight = FontWeights.Normal;
            button.Padding = new Thickness(11, 0, 11, 0);
            button.Content = prefix + LabelFor(choices, getCurrent()) + "  ▾";
            button.Click += delegate
            {
                ContextMenu menu = new ContextMenu();
                menu.Style = Theme.MenuStyle;
                string selected = getCurrent();
                for (int i = 0; i < choices.Length; i++)
                {
                    string key = choices[i].Key;
                    MenuItem item = new MenuItem();
                    item.Style = Theme.MenuItemStyle;
                    item.Header = (key == selected ? "✓  " : "    ") + choices[i].Label;
                    item.Click += delegate
                    {
                        onChoose(key);
                        button.Content = prefix + LabelFor(choices, getCurrent()) + "  ▾";
                    };
                    menu.Items.Add(item);
                }
                menu.PlacementTarget = button;
                menu.Placement = PlacementMode.Bottom;
                menu.IsOpen = true;
            };
            return button;
        }

        private static string LabelFor(Choice[] choices, string key)
        {
            for (int i = 0; i < choices.Length; i++)
                if (choices[i].Key == key) return choices[i].Label;
            return key ?? "";
        }

        public static void OpenContextMenu(FrameworkElement anchor, ContextMenu menu)
        {
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        public static ContextMenu Menu(params MenuItem[] items)
        {
            ContextMenu menu = new ContextMenu();
            menu.Style = Theme.MenuStyle;
            for (int i = 0; i < items.Length; i++) menu.Items.Add(items[i]);
            return menu;
        }

        public static MenuItem MenuItem(string header, RoutedEventHandler click)
        {
            MenuItem item = new MenuItem();
            item.Style = Theme.MenuItemStyle;
            item.Header = header;
            if (click != null) item.Click += click;
            return item;
        }

        public static Border Badge(string text, string kind)
        {
            Brush fg, bg;
            if (kind == "danger") { fg = Theme.Danger; bg = Theme.DangerDim; }
            else if (kind == "warning") { fg = Theme.Warning; bg = Theme.WarningDim; }
            else if (kind == "info") { fg = Theme.Info; bg = Theme.PurpleDim; }
            else if (kind == "purple") { fg = Theme.Purple; bg = Theme.PurpleDim; }
            else { fg = Theme.Accent; bg = Theme.SuccessDim; }
            return Chip(text, fg, bg);
        }

        public static string Shorten(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Length <= max) return value;
            return value.Substring(0, Math.Max(1, max - 1)) + "…";
        }

        public static string FormatDate(string iso, string fallback)
        {
            return IsoTime.LocalDisplay(iso, fallback);
        }

        public static void ApplyWindowBase(Window window)
        {
            window.FontFamily = Theme.Font;
            window.Foreground = Theme.Text;
            window.Background = Theme.Bg;
        }
    }

    /// <summary>只上报 Caps Lock 的锁定状态，不拦截按键或替换系统输入。</summary>
    internal sealed class CapsLockGuard
    {
        [DllImport("user32.dll")]
        private static extern short GetKeyState(int nVirtKey);
        private bool _tracked;
        private bool _current;
        private Action _refresh;
        private FrameworkElement _root;
        internal bool CurrentlyOn { get { return _current; } }
        internal void Refresh(bool value)
        {
            if (!_tracked) return;
            if (_current != value)
            {
                _current = value;
                if (_refresh != null) _refresh();
            }
        }
        private bool IsFocused()
        {
            return _tracked && _root != null && _root.IsVisible && _root.IsKeyboardFocusWithin;
        }
        private void Changed(object sender, KeyboardEventArgs e)
        {
            if (!IsFocused()) return;
            bool caps = false;
            try { caps = (GetKeyState(0x14) & 1) == 1; } catch { }
            Refresh(caps);
        }
        internal void Attach(FrameworkElement root, Action refresh)
        {
            if (root == null || refresh == null) return;
            _refresh = refresh;
            _root = root;
            _tracked = true;
            root.PreviewKeyDown += Changed;
            root.GotKeyboardFocus += Changed;
            root.LostKeyboardFocus += Changed;
            root.IsVisibleChanged += delegate { if (IsFocused()) Changed(root, null); };
        }
        internal void ForceForTest(bool value)
        {
            Refresh(value);
        }
    }
    /// <summary>复制敏感文本后按设置自动清空剪贴板；只清理仍属于自己的那一条复制内容。</summary>
    public sealed class ClipboardGuard
    {
        private readonly DispatcherTimer _timer;
        private string _secret;
        private DateTime _dueUtc;
        private int _seconds;
        public event Action AutoCleared;

        public ClipboardGuard(int seconds)
        {
            _seconds = seconds;
            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += OnTick;
        }

        public int Seconds { get { return _seconds; } }
        public bool HasPendingSecret { get { return _secret != null && _seconds > 0; } }

        public void Configure(int seconds)
        {
            _seconds = seconds;
            if (_seconds <= 0)
            {
                _timer.Stop();
                _secret = null;
            }
            else if (_secret != null)
            {
                _dueUtc = DateTime.UtcNow.AddSeconds(_seconds);
                _timer.Start();
            }
        }

        public bool CopyPlain(string text)
        {
            try
            {
                Clipboard.SetText(text ?? "");
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Warn("写入剪贴板失败：" + ex.Message);
                return false;
            }
        }

        public bool CopySecret(string text)
        {
            try
            {
                Clipboard.SetText(text ?? "");
            }
            catch (Exception ex)
            {
                AppLog.Warn("写入敏感剪贴板内容失败：" + ex.Message);
                return false;
            }
            _secret = text ?? "";
            if (_seconds > 0)
            {
                _dueUtc = DateTime.UtcNow.AddSeconds(_seconds);
                _timer.Start();
            }
            else
            {
                _secret = null;
                _timer.Stop();
            }
            return true;
        }

        public void ClearNowIfOwned()
        {
            _timer.Stop();
            try
            {
                if (_secret != null && Clipboard.ContainsText() && Clipboard.GetText() == _secret) Clipboard.Clear();
            }
            catch
            {
                // 剪贴板可能被其他程序占用；失败不阻断锁定或退出。
            }
            _secret = null;
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_secret == null || DateTime.UtcNow < _dueUtc) return;
            bool cleared = false;
            try
            {
                if (Clipboard.ContainsText() && Clipboard.GetText() == _secret)
                {
                    Clipboard.Clear();
                    cleared = true;
                }
            }
            catch
            {
            }
            _secret = null;
            _timer.Stop();
            if (cleared && AutoCleared != null) AutoCleared();
        }
    }
}
