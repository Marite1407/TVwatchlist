using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using TvWatchlistApp.Data;

namespace TvWatchlistApp
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await Db.InitAsync();
            await EnsureWebReady();
            await ReloadWatchlistAsync();

            NavigateToSymbol(SymbolBox.Text);
        }

        private async Task EnsureWebReady()
        {
            if (Web.CoreWebView2 != null) return;

            await Web.EnsureCoreWebView2Async();
            var core = Web.CoreWebView2;
            if (core == null) return;
            core.Settings.AreDevToolsEnabled = true;
            core.Settings.AreDefaultContextMenusEnabled = true;
        }

        private void NavigateToSymbol(string symbol)
        {
            symbol = (symbol ?? "").Trim();
            if (string.IsNullOrWhiteSpace(symbol))
            {
                MessageBox.Show("Sisesta sümbol, nt NASDAQ:NVDA");
                return;
            }

            var url = $"https://www.tradingview.com/chart/?symbol={Uri.EscapeDataString(symbol)}";
            Web.Source = new Uri(url);
        }

        private async Task ReloadWatchlistAsync()
        {
            var symbols = await Db.GetSymbolsAsync();
            Watchlist.ItemsSource = symbols;
        }

        private async void Open_Click(object sender, RoutedEventArgs e)
        {
            await EnsureWebReady();
            NavigateToSymbol(SymbolBox.Text);
        }

        private async void Add_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var sym = (SymbolBox.Text ?? "").Trim();
                await Db.AddSymbolAsync(sym);
                await ReloadWatchlistAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Lisa ebaõnnestus");
            }
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            var selected = Watchlist.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selected))
            {
                MessageBox.Show("Vali vasakult listist sümbol, mida kustutada.");
                return;
            }

            await Db.DeleteSymbolAsync(selected);
            await ReloadWatchlistAsync();
        }

        private void Watchlist_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var selected = Watchlist.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selected)) return;

            SymbolBox.Text = selected;
            NavigateToSymbol(selected);
        }
        private void SymbolBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                NavigateToSymbol(SymbolBox.Text);
            }
        }
    }
}
