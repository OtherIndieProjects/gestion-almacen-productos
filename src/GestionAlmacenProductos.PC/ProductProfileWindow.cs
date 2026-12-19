using System.Windows;
using System.Windows.Controls;

namespace GestionAlmacenProductos.PC;

public static class ProductProfile
{
    public const string Generic = "genericos";
    public const string Food = "alimentacion";
    public const string Chemical = "quimicos";
    public const string Pharmacy = "farmacia";

    public static bool ShowsFood(string profile) => profile is Generic or Food;
    public static bool ShowsChemical(string profile) => profile is Generic or Chemical;
    public static bool ShowsCold(string profile) => profile is Generic or Food or Chemical or Pharmacy;
    public static bool ShowsSerial(string profile) => profile is Generic or Pharmacy;
}

public sealed class ProductProfileWindow : Window
{
    public string? Chosen { get; private set; }

    public ProductProfileWindow()
    {
        Title = "Tipo de producto";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock
        {
            Text = "Elige qué enseña este puesto. Se puede cambiar en Herramientas.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16),
        });
        Add(panel, "Productos genéricos", ProductProfile.Generic);
        Add(panel, "Productos alimentación", ProductProfile.Food);
        Add(panel, "Productos químicos", ProductProfile.Chemical);
        Add(panel, "Productos farmacia", ProductProfile.Pharmacy);
        Content = panel;
    }

    private void Add(StackPanel panel, string label, string value)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(12, 8, 12, 8) };
        button.Click += (_, _) =>
        {
            Chosen = value;
            DialogResult = true;
            Close();
        };
        panel.Children.Add(button);
    }
}
