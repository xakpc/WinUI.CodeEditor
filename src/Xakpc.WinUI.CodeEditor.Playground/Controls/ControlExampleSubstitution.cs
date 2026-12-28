using Microsoft.UI.Xaml;

namespace Xakpc.WinUI.CodeEditor.Playground.Controls;

/// <summary>
/// Maps a <c>$(Key)</c> placeholder in a <see cref="ControlExample"/> XAML or C# snippet to a live option value.
/// </summary>
public sealed partial class ControlExampleSubstitution : DependencyObject
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value),
        typeof(object),
        typeof(ControlExampleSubstitution),
        new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.Register(
        nameof(IsEnabled),
        typeof(bool),
        typeof(ControlExampleSubstitution),
        new PropertyMetadata(true, OnChanged));

    public event Action? ValueChanged;

    public string Key { get; set; } = string.Empty;

    public object? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool IsEnabled
    {
        get => (bool)GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    public string ValueAsString(bool lowerCase = false)
    {
        if (!IsEnabled || Value is null) return string.Empty;
        string text = Value switch
        {
            bool b => b ? "True" : "False",
            _ => Value.ToString() ?? string.Empty
        };
        return lowerCase ? text.ToLowerInvariant() : text;
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ControlExampleSubstitution sub) sub.ValueChanged?.Invoke();
    }
}
