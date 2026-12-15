using System.Windows;
using System.Windows.Controls;
using Kj.Core;

namespace Kj.App;

/// <summary>Jednoduchý dialog pro zadání hodnoty.</summary>
public sealed class InputBox : Window
{
    readonly TextBox box = new() { MinWidth = 260 };
    InputBox(Window owner, string title, string prompt, string value)
    {
        Owner = owner; Title = title; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var sp = new StackPanel { Margin = new Thickness(14) };
        sp.Children.Add(new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 });
        box.Text = value; sp.Children.Add(box);
        var b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 }; ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Storno", IsCancel = true, MinWidth = 80, Margin = new Thickness(6, 0, 0, 0) };
        b.Children.Add(ok); b.Children.Add(cancel); sp.Children.Add(b);
        Content = sp;
        Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
    }
    public static string? Ask(Window owner, string title, string prompt, string value = "")
    {
        var d = new InputBox(owner, title, prompt, value);
        return d.ShowDialog() == true ? d.box.Text : null;
    }
}

/// <summary>Přiřazení sloupců ceníku CSV (kód, cena, měna, DPH).</summary>
public sealed class CsvMapDialog : Window
{
    readonly ComboBox code = new(), price = new(), cur = new(), vat = new();
    public int CodeCol => code.SelectedIndex;
    public int PriceCol => price.SelectedIndex;
    public string Currency => (cur.SelectedItem as ComboBoxItem)?.Content as string ?? "CZK";
    public bool WithVat => vat.SelectedIndex == 1;

    public CsvMapDialog(Window owner, List<string> head, int cc, int pc, int rows, string file)
    {
        Owner = owner; Title = "Import ceníku CSV"; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var g = new Grid { Margin = new Thickness(14) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
        void Row(string l, Control c)
        {
            int r = g.RowDefinitions.Count; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var t = new TextBlock { Text = l, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 4) }; Grid.SetRow(t, r); g.Children.Add(t);
            c.Margin = new Thickness(0, 4, 0, 4); Grid.SetRow(c, r); Grid.SetColumn(c, 1); g.Children.Add(c);
        }
        for (int j = 0; j < head.Count; j++) { var h = string.IsNullOrWhiteSpace(head[j]) ? $"sloupec {j + 1}" : head[j]; code.Items.Add(h); price.Items.Add(h); }
        code.SelectedIndex = Math.Clamp(cc, 0, head.Count - 1); price.SelectedIndex = Math.Clamp(pc, 0, head.Count - 1);
        cur.Items.Add(new ComboBoxItem { Content = "CZK" }); cur.Items.Add(new ComboBoxItem { Content = "EUR" }); cur.SelectedIndex = 0;
        vat.Items.Add("bez DPH"); vat.Items.Add("s DPH"); vat.SelectedIndex = 0;
        Row("Sloupec s kódem", code); Row("Sloupec s cenou", price); Row("Měna", cur); Row("Cena je", vat);
        var b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = $"Importovat {rows} řádků z {file}", IsDefault = true }; ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Storno", IsCancel = true, MinWidth = 80, Margin = new Thickness(6, 0, 0, 0) };
        b.Children.Add(ok); b.Children.Add(cancel);
        int rr = g.RowDefinitions.Count; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(b, rr); Grid.SetColumnSpan(b, 2); g.Children.Add(b);
        Content = g;
    }
}
