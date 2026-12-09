using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Windows.UI;

namespace Nova
{
    public enum NovaTheme
    {
        GalaxysEdge,
        Light,
        Dark
    }

    internal enum NovaTextSize
    {
        Small,
        Standard,
        Large,
        ExtraLarge
    }

    internal enum NovaReportRange
    {
        Last30Days,
        Last90Days,
        AllDates
    }

    internal sealed record NovaPreferences
    {
        public NovaTheme Theme { get; set; } = NovaTheme.GalaxysEdge;
        public bool LargeText { get; set; }
        public NovaTextSize? TextSize { get; set; }
        public string StartupPage { get; set; } = "Home";
        public NovaReportRange DefaultReportRange { get; set; }

        //Keep the size from preferences saved before Small and Extra Large were added
        internal NovaTextSize EffectiveTextSize => TextSize is NovaTextSize size && Enum.IsDefined(size)
            ? size : LargeText ? NovaTextSize.Large : NovaTextSize.Standard;
        public DateTimeOffset? LastBackupAt { get; set; }
        public string LastBackupPath { get; set; } = "";
        public string BusinessName { get; set; } = "";
        public string BusinessAddress { get; set; } = "";
        public string BusinessPhone { get; set; } = "";
        public string BusinessEmail { get; set; } = "";
        public string DefaultPaymentTerms { get; set; } = "";
        public decimal? DefaultSalesTaxRate { get; set; }

        internal string DefaultSalesTaxText => DefaultSalesTaxRate?.ToString(CultureInfo.CurrentCulture) ?? "";
    }

    public sealed class NovaFontSizes : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public double Size12 => NovaAppearance.TextSize(12);
        public double Size13 => NovaAppearance.TextSize(13);
        public double Size14 => NovaAppearance.TextSize(14);
        public double Size15 => NovaAppearance.TextSize(15);
        public double Size16 => NovaAppearance.TextSize(16);
        public double Size17 => NovaAppearance.TextSize(17);
        public double Size18 => NovaAppearance.TextSize(18);
        public double Size19 => NovaAppearance.TextSize(19);
        public double Size20 => NovaAppearance.TextSize(20);
        public double Size21 => NovaAppearance.TextSize(21);
        public double Size22 => NovaAppearance.TextSize(22);
        public double Size23 => NovaAppearance.TextSize(23);
        public double Size24 => NovaAppearance.TextSize(24);
        public double Size26 => NovaAppearance.TextSize(26);
        public double Size28 => NovaAppearance.TextSize(28);
        public double Size30 => NovaAppearance.TextSize(30);
        public double Size32 => NovaAppearance.TextSize(32);
        public double Size36 => NovaAppearance.TextSize(36);

        internal void Refresh()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    internal static class NovaAppearance
    {
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Nova", "preferences.json");

        public static NovaPreferences Preferences { get; private set; } = new NovaPreferences();

        private static readonly (string Name, string Galaxy, string Dark, string Light)[] Palette =
        {
            ("Canvas", "121217", "101010", "F5F6FA"),
            ("Sidebar", "1A1822", "171717", "E9EAF2"),
            ("Surface", "201E27", "202020", "FFFFFF"),
            ("Inset", "19171F", "151515", "F9FAFC"),
            ("TintedSurface", "211D29", "252525", "F2F0F8"),
            ("Section", "292430", "2D2D2D", "EBEDF5"),
            ("Hover", "2B2637", "303030", "DFE2ED"),
            ("Selected", "372E49", "3C3C3C", "DBD5F1"),
            ("SelectedHover", "433956", "474747", "CEC6ED"),
            ("Border", "494052", "555555", "C0C5D4"),
            ("InputBorder", "4E426F", "747474", "A7AEC0"),
            ("Accent", "7558AE", "4F4F4F", "6043A2"),
            ("AccentText", "D1BCFF", "FFFFFF", "51348E"),
            ("Text", "F5F1FB", "FFFFFF", "222437"),
            ("Muted", "BBB2C7", "FFFFFF", "50566B"),
            ("Danger", "FFB1BB", "FFFFFF", "A2253C"),
            ("DangerBorder", "A45D6C", "8C8C8C", "B75062"),
            ("Month", "352C45", "353535", "E8E2F5"),
            ("MonthBorder", "6E598E", "767676", "ACA0CC"),
        };

        public static void Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    Preferences = JsonSerializer.Deserialize<NovaPreferences>(File.ReadAllText(SettingsPath)) ?? new NovaPreferences();
                    if (!Enum.IsDefined(Preferences.Theme))
                    {
                        Preferences.Theme = NovaTheme.GalaxysEdge;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Preferences = new NovaPreferences();
            }
        }

        public static void Save(NovaPreferences? updated = null)
        {
            updated ??= Preferences;
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            string temporary = SettingsPath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(updated));
            File.Move(temporary, SettingsPath, overwrite: true);
            Preferences = updated;
        }

        public static void Apply(FrameworkElement windowRoot)
        {
            foreach (var color in Palette)
            {
                string hex = Preferences.Theme == NovaTheme.Light ? color.Light
                    : Preferences.Theme == NovaTheme.Dark ? color.Dark : color.Galaxy;

                uint value = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                Brush(color.Name).Color = Color.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value);
            }

            ((SolidColorBrush)Application.Current.Resources["NavigationViewDefaultPaneBackground"]).Color = Brush("Sidebar").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewExpandedPaneBackground"]).Color = Brush("Sidebar").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewItemForeground"]).Color = Brush("Text").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewItemForegroundPointerOver"]).Color = Brush("Text").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewItemForegroundSelected"]).Color = Brush("Text").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewItemForegroundSelectedPointerOver"]).Color = Brush("Text").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewItemBackgroundPointerOver"]).Color = Brush("Hover").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewItemBackgroundSelected"]).Color = Brush("Selected").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewItemBackgroundSelectedPointerOver"]).Color = Brush("SelectedHover").Color;
            ((SolidColorBrush)Application.Current.Resources["NavigationViewSelectionIndicatorForeground"]).Color = Brush("AccentText").Color;
            ((SolidColorBrush)Application.Current.Resources["ListViewItemBackgroundSelected"]).Color = Brush("Selected").Color;
            ((SolidColorBrush)Application.Current.Resources["ListViewItemBackgroundSelectedPointerOver"]).Color = Brush("SelectedHover").Color;
            ((SolidColorBrush)Application.Current.Resources["ListViewItemBackgroundPointerOver"]).Color = Brush("Hover").Color;

            windowRoot.RequestedTheme = Preferences.Theme == NovaTheme.Light ? ElementTheme.Light : ElementTheme.Dark;
            ((NovaFontSizes)Application.Current.Resources["NovaFonts"]).Refresh();
        }

        public static SolidColorBrush Brush(string name)
        {
            return (SolidColorBrush)Application.Current.Resources["Nova" + name + "Brush"];
        }

        public static double TextSize(double standard)
        {
            double scale = Preferences.EffectiveTextSize switch
            {
                NovaTextSize.Small => 0.90,
                NovaTextSize.Large => 1.15,
                NovaTextSize.ExtraLarge => 1.30,
                _ => 1.0
            };

            return Math.Round(standard * scale);
        }
    }
}