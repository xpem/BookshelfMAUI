namespace Bookshelf.Utils;

/// <summary>
/// Acesso, em código, às cores definidas em Resources/Styles/Colors.xaml.
/// </summary>
public static class AppColors
{
    public static Color Success => Get("Success");

    public static Color Warning => Get("Warning");

    public static Color Danger => Get("Danger");

    public static Color Inactive => Get("Inactive");

    private static Color Get(string key) =>
        Application.Current is not null
        && Application.Current.Resources.TryGetValue(key, out object value)
        && value is Color color
            ? color
            : Colors.Gray;
}
