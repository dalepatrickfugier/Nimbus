using System.Reflection;
using Eto.Drawing;
using Eto.Forms;

namespace Nimbus;

/// <summary>
/// A simple About box that shows the Nimbus artwork alongside the assembly metadata
/// (product, version, description, copyright, company) read from the running assembly.
/// </summary>
public sealed class AboutDialog : Dialog
{
    public AboutDialog()
    {
        var asm = Assembly.GetExecutingAssembly();

        var product = Attribute<AssemblyProductAttribute>(asm, a => a.Product);
        var company = Attribute<AssemblyCompanyAttribute>(asm, a => a.Company);
        var copyright = Attribute<AssemblyCopyrightAttribute>(asm, a => a.Copyright);
        var description = Attribute<AssemblyDescriptionAttribute>(asm, a => a.Description);
        var version = asm.GetName().Version?.ToString(3) ?? "1.0.0";
        if (string.IsNullOrEmpty(product))
            product = "Nimbus";

        Title = $"About {product}";
        Resizable = false;
        try { Icon = Icon.FromResource("Nimbus.Resources.Nimbus.ico"); }
        catch { /* icon is optional */ }

        var info = new StackLayout
        {
            Orientation = Orientation.Vertical,
            Spacing = 6,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Items =
            {
                new Label { Text = Escape(product), Font = SystemFonts.Bold(16) },
                new Label { Text = $"Version {version}" },
                new Label { Text = Escape(description), Wrap = WrapMode.Word, Width = 280 },
                new StackLayoutItem(null, expand: true),
                new Label { Text = Escape(copyright) },
                new Label { Text = Escape(company) },
            },
        };

        var ok = new Button { Text = "OK", Width = 90 };
        ok.Click += (_, _) => Close();
        DefaultButton = ok;
        AbortButton = ok;

        var layout = new DynamicLayout { Padding = new Padding(16), DefaultSpacing = new Size(16, 14) };

        layout.BeginHorizontal();
        var image = TryLoadArtwork(asm);
        if (image is not null)
            layout.Add(image);
        layout.Add(info, xscale: true);
        layout.EndHorizontal();

        layout.BeginHorizontal();
        layout.Add(null, xscale: true);
        layout.Add(ok);
        layout.EndHorizontal();

        Content = layout;
    }

    private static Control? TryLoadArtwork(Assembly asm)
    {
        try
        {
            var name = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("Nimbus.jpg", StringComparison.OrdinalIgnoreCase));
            if (name is null)
                return null;

            using var stream = asm.GetManifestResourceStream(name);
            if (stream is null)
                return null;

            return new ImageView { Image = new Bitmap(stream), Size = new Size(150, 200) };
        }
        catch
        {
            return null; // artwork is decorative — never block the dialog on it
        }
    }

    private static string Attribute<T>(Assembly asm, Func<T, string?> select) where T : Attribute =>
        asm.GetCustomAttribute<T>() is { } attr ? select(attr) ?? string.Empty : string.Empty;

    // Eto's WPF Label treats '&' as an access-key marker and strips it; double it so a
    // literal ampersand (e.g. "McNeel & Associates") displays.
    private static string Escape(string text) => text.Replace("&", "&&");
}
