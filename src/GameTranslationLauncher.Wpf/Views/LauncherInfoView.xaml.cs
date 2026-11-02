using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameTranslationLauncher.Wpf.ViewModels;
using MaterialDesignThemes.Wpf;

namespace GameTranslationLauncher.Wpf.Views;

/// <summary>Presentation-only content for the Info panel.</summary>
public partial class LauncherInfoView : UserControl
{
    private bool english;
    private int section;
    private readonly string version = typeof(LauncherInfoView).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(LauncherInfoView).Assembly.GetName().Version?.ToString() ?? "—";

    public LauncherInfoView() => InitializeComponent();

    private string T(string vi, string en) => english ? en : vi;

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible) return;
        english = (DataContext as GameLibraryViewModel)?.Settings.DisplayLanguage == "en";
        TitleText.Text = T("Thông tin & hướng dẫn", "About & help");
        AboutButton.Content = IconLabel(PackIconKind.InformationOutline, T("Giới thiệu", "About"));
        GuideButton.Content = IconLabel(PackIconKind.BookOpenPageVariantOutline, T("Hướng dẫn", "Getting started"));
        FaqButton.Content = IconLabel(PackIconKind.HelpCircleOutline, T("Câu hỏi thường gặp", "FAQ"));
        SupportButton.Content = IconLabel(PackIconKind.Lifebuoy, T("Hỗ trợ", "Support"));
        VersionText.Text = T("Phiên bản ", "Version ") + version;
        CloseButton.ToolTip = T("Đóng · Esc", "Close · Esc");
        section = 0;
        RenderSection();
        CloseButton.Focus();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        (DataContext as GameLibraryViewModel)?.HideInfoCommand.Execute(null);
        e.Handled = true;
    }

    private void SelectSection(object sender, RoutedEventArgs e)
    {
        section = int.Parse((string)((Button)sender).Tag);
        RenderSection();
    }

    private TextBlock Text(string text, double size = 12, bool heading = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, LineHeight = size * 1.65,
            FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, heading ? 12 : 18) };
        block.SetResourceReference(TextBlock.ForegroundProperty, heading ? "BrushTextPrimary" : "BrushTextMuted");
        return block;
    }

    private void Paragraph(string vi, string en) => ContentPanel.Children.Add(Text(T(vi, en)));
    private void Heading(string vi, string en) => ContentPanel.Children.Add(Text(T(vi, en), 18, true));

    private void Question(string vi, string en, string answerVi, string answerEn)
    {
        var expander = new Expander { Header = Text(T(vi, en), 12, true),
            Content = Text(T(answerVi, answerEn)), Margin = new Thickness(0, 0, 0, 12) };
        expander.SetResourceReference(Control.ForegroundProperty, "BrushTextPrimary");
        ContentPanel.Children.Add(Card(expander));
    }

    private static StackPanel IconLabel(PackIconKind kind, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new PackIcon { Kind = kind, Width = 18, Height = 18,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        caption.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });
        row.Children.Add(caption);
        return row;
    }

    private static Border Card(UIElement content)
    {
        var card = new Border { Child = content, Padding = new Thickness(16), CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 10) };
        card.SetResourceReference(Border.BackgroundProperty, "BrushCard");
        card.SetResourceReference(Border.BorderBrushProperty, "BrushBorder");
        return card;
    }

    private void InfoRow(StackPanel parent, string label, string value)
    {
        var row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };
        var valueBlock = Text(value, 12, true);
        valueBlock.Margin = new Thickness(12, 0, 0, 0);
        valueBlock.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(valueBlock, Dock.Right);
        row.Children.Add(valueBlock);
        var labelBlock = Text(label);
        labelBlock.Margin = new Thickness(0);
        row.Children.Add(labelBlock);
        parent.Children.Add(row);
    }

    private void Step(PackIconKind kind, string titleVi, string titleEn, string bodyVi, string bodyEn)
    {
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = new PackIcon { Kind = kind, Width = 28, Height = 28, Margin = new Thickness(0, 2, 0, 0) };
        icon.SetResourceReference(Control.ForegroundProperty, "BrushAccent");
        layout.Children.Add(icon);
        var content = new StackPanel();
        var title = Text(T(titleVi, titleEn), 13, true);
        title.Margin = new Thickness(0, 0, 0, 5);
        content.Children.Add(title);
        var body = Text(T(bodyVi, bodyEn));
        body.Margin = new Thickness(0);
        content.Children.Add(body);
        Grid.SetColumn(content, 1);
        layout.Children.Add(content);
        ContentPanel.Children.Add(Card(layout));
    }

    private void RenderSection()
    {
        ContentPanel.Children.Clear();
        ContentScroll.ScrollToTop();
        StatusText.Text = T("TG Launcher · Giới thiệu & Trợ giúp", "TG Launcher · About & Help");
        var buttons = new[] { AboutButton, GuideButton, FaqButton, SupportButton };
        for (var i = 0; i < buttons.Length; i++)
        {
            buttons[i].SetResourceReference(ForegroundProperty, i == section ? "BrushAccent" : "BrushTextPrimary");
            buttons[i].FontWeight = i == section ? FontWeights.SemiBold : FontWeights.Normal;
            buttons[i].SetResourceReference(BackgroundProperty, i == section ? "BrushCardStrong" : "BrushModal");
            buttons[i].SetResourceReference(BorderBrushProperty, i == section ? "BrushAccent" : "BrushModal");
        }
        switch (section)
        {
            case 0:
                var brand = new Grid { Margin = new Thickness(0, 0, 0, 24) };
                brand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(94) });
                brand.ColumnDefinitions.Add(new ColumnDefinition());
                brand.Children.Add(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/TGLauncher;component/Resources/tg-minimal-logo-red.png")),
                    Width = 78, Height = 78, HorizontalAlignment = HorizontalAlignment.Left });
                var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var caption = Text("TRANSLATION GAME LAUNCHER", 9);
                caption.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccent");
                caption.Margin = new Thickness(0, 0, 0, 6);
                brandText.Children.Add(caption);
                var brandTitle = Text("TG Launcher", 26, true);
                brandTitle.Margin = new Thickness(0, 0, 0, 6);
                brandText.Children.Add(brandTitle);
                var tagline = Text(T("Mang ngôn ngữ của bạn vào thế giới game.", "Bring your language into your games."), 11);
                tagline.Margin = new Thickness(0);
                brandText.Children.Add(tagline);
                Grid.SetColumn(brandText, 1);
                brand.Children.Add(brandText);
                ContentPanel.Children.Add(brand);
                Paragraph("Quản lý, cài đặt, cập nhật và gỡ các bản Việt hóa trong một thư viện thống nhất.", "Manage, install, update and uninstall Vietnamese translations in one library.");
                var information = new StackPanel();
                InfoRow(information, T("Phiên bản Launcher", "Launcher version"), version);
                InfoRow(information, T("Nền tảng", "Platform"), $"Windows · {RuntimeInformation.ProcessArchitecture}");
                InfoRow(information, T("Ngôn ngữ giao diện", "Interface language"), english ? "English" : "Tiếng Việt");
                ContentPanel.Children.Add(Card(information));
                break;
            case 1:
                Heading("Bắt đầu với Launcher", "Getting started");
                Step(PackIconKind.Numeric1CircleOutline, "Chọn game và thư mục", "Select a game and folder",
                    "Chọn tựa game trong thư viện, sau đó chọn đúng thư mục cài đặt theo hướng dẫn của game.", "Select a title in the library, then choose its installation folder following the game's instructions.");
                Step(PackIconKind.Numeric2CircleOutline, "Kiểm tra bản Việt hóa", "Check the translation",
                    "Đọc phiên bản tương thích và các yêu cầu hiển thị trong phần chi tiết trước khi cài.", "Read compatibility information and requirements in the details panel before installing.");
                Step(PackIconKind.Numeric3CircleOutline, "Cài đặt và chơi", "Install and play",
                    "Chờ cài đặt hoàn tất rồi khởi động game. Làm theo ghi chú riêng nếu game yêu cầu đổi ngôn ngữ hoặc khởi động lại.", "Wait for installation to finish, then launch the game. Follow specific notes if a language change or full restart is required.");
                break;
            case 2:
                Heading("Câu hỏi thường gặp", "Frequently asked questions");
                Question("Chép Việt hóa bằng tay, Launcher có gỡ được không?", "Can Launcher remove a manually installed translation?",
                    "Launcher chỉ có thể khôi phục những bản cài do chính Launcher quản lý. Với bản chép tay, làm theo hướng dẫn gỡ của gói dịch và kiểm tra file gốc trước khi cài lại.", "Launcher can restore installations it manages. For manually copied translations, follow the package's removal instructions and check the original files before reinstalling.");
                Question("Game cập nhật xong không nhận Việt hóa?", "Translation stopped working after a game update?",
                    "Bản cập nhật có thể thay đổi hoặc ghi đè file dịch. Kiểm tra phiên bản tương thích và hướng dẫn riêng của game trước khi cài lại.", "Updates may change or overwrite translated files. Check compatibility and the game's instructions before reinstalling.");
                Question("Vì sao game hiển thị Chưa Việt hóa?", "Why does a game show Translation unavailable?",
                    "Game đã có tab giới thiệu nhưng chưa có gói Việt hóa trong Launcher. Các thao tác cài và gỡ sẽ khả dụng khi gói dịch được phát hành.", "The game has an introduction page but no translation package in Launcher yet. Installation and removal become available when a package is released.");
                Question("Làm gì khi gặp xung đột file?", "What should I do about file conflicts?",
                    "Xem chi tiết các file được cảnh báo. Kiểm tra mod hoặc bản Việt hóa cũ; không xóa file game khi chưa xác định được nguồn gốc.", "Review the flagged files and check existing mods or translations. Identify the files before deleting any game data.");
                break;
            case 3:
                Heading("Hỗ trợ", "Support");
                Paragraph("Khi báo lỗi, kèm tên game, phiên bản bản dịch, thao tác gây lỗi và ảnh chụp thông báo.", "When reporting a problem, include the game, translation version, steps to reproduce and a screenshot of the error.");
                ContentPanel.Children.Add(new Button { Content = IconLabel(PackIconKind.Facebook, T("Liên hệ qua Facebook", "Contact via Facebook")),
                    Command = (DataContext as GameLibraryViewModel)?.Settings.OpenFacebookCommand, Style = (Style)FindResource("InfoButton") });
                ContentPanel.Children.Add(new Button { Content = IconLabel(PackIconKind.Github, "GitHub"), Command = (DataContext as GameLibraryViewModel)?.Settings.OpenGitHubCommand,
                    Style = (Style)FindResource("InfoButton") });
                var linkStatus = Text(string.Empty);
                linkStatus.SetBinding(TextBlock.TextProperty, "Settings.ActionStatusText");
                ContentPanel.Children.Add(linkStatus);
                Paragraph("Các liên kết dùng cùng kênh liên hệ đã cấu hình trong Cài đặt.", "These links use the same contact channels configured in Settings.");
                break;
        }
    }
}
