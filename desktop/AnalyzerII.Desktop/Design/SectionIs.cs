using AnalyzerII.Core.Shell;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AnalyzerII.Desktop;

/// <summary>
/// Shows a page for the selected section. The parameter is a section id, or "tool" for any section
/// that opens a tool window, or "planned" for any section that is not available yet.
/// </summary>
public sealed class SectionIs : IValueConverter
{
    public static bool Matches(NavigationSection? section, string? page) => section is not null && page switch
    {
        "tool" => section.OpensTool is not null,
        "planned" => !section.Available,
        _ => section.Id == page,
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Matches(value as NavigationSection, parameter as string) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
