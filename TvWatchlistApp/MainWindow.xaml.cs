using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using TvWatchlistApp.Data;
using System.Text.Json;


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

            NavigateToSymbol("NASDAQ:NVDA");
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
            symbol = NormalizeSymbol(symbol);
            if (string.IsNullOrWhiteSpace(symbol))
                return;

            var url = $"https://www.tradingview.com/chart/?symbol={Uri.EscapeDataString(symbol)}";
            Web.Source = new Uri(url);
        }

        private string NormalizeSymbol(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";

            var s = input.Trim();

            // Võta ainult esimene "token" kuni tühikuni (eemaldab hinna, nooled, % jne)
            // "TSLA 485.40 ▼ -0.03%" -> "TSLA"
            // "NASDAQ:NVDA" -> "NASDAQ:NVDA"
            // "BTCUSD 89,109 ▲ +2.22%" -> "BTCUSD"
            var first = s.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];

            // Vahel võib lõpus olla koma vms
            first = first.Trim().Trim(',', ';');

            return first.ToUpperInvariant();
        }


        private async Task ReloadWatchlistAsync()
        {
            var symbols = await Db.GetSymbolsAsync();

            var clean = symbols
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => NormalizeSymbol(s!))
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct()
                .ToList();

            Watchlist.ItemsSource = clean;
        }

        private async void Add_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var raw = await GetSymbolFromWebAsync();
                var sym = NormalizeSymbol(raw);

                if (string.IsNullOrWhiteSpace(sym))
                {
                    MessageBox.Show("Ei saanud sümbolit kätte. Ava enne chart.");
                    return;
                }

                var added = await Db.AddSymbolAsync(sym);
                if (!added)
                {
                    MessageBox.Show("See sümbol on juba watchlistis.");
                    return;
                }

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

        private async void Watchlist_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var selected = Watchlist.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selected)) return;

            await EnsureWebReady();

            // oluline: normaliseeri enne navigeerimist
            var norm = NormalizeSymbol(selected);
            if (string.IsNullOrWhiteSpace(norm)) return;

            NavigateToSymbol(norm);
        }

        private async Task<string?> GetSymbolFromWebAsync()
        {
            await EnsureWebReady();

            // 1) Proovi lugeda sümbol DOM-ist (TradingView UI-st)
            try
            {
                // See skript proovib mitu erinevat kohta.
                // Kui leiab teksti, tagastab selle; muidu null.
                var js = @"
            (() => {
              const clean = (s) => (s || '').replace(/\s+/g,' ').trim();

              // 1) kõigepealt proovi leida aktiivne ticker/legend (erinevates layoutides)
              const selectors = [
                // legend / instrument header (tihti sisaldab tickerit)
                '[data-name=""legend-source-title""]',
                '[data-name=""legend-symbol-title""]',
                // symbol search field / header
                '[data-name=""header-toolbar-symbol-search""]',
                // mõnikord on ticker lihtsalt lingis/labelis
                'a[href*=""symbol=""]',
              ];

              for (const sel of selectors) {
                const el = document.querySelector(sel);
                const txt = clean(el?.textContent);
                if (txt) return txt;
              }

              // 2) fallback: document.title (tihti sisaldab tickerit)
              const t = clean(document.title);
              if (t) return t;

              return null;
            })()
            ";
                var raw = await Web.CoreWebView2.ExecuteScriptAsync(js);

                // raw on JSON string (nt ""BTCUSD"" või null)
                if (!string.IsNullOrWhiteSpace(raw) && raw != "null")
                {
                    var s = JsonSerializer.Deserialize<string>(raw);
                    s = (s ?? "").Trim();

                    // Kui title tuli pikalt (nt "BTCUSD — TradingView"), lõikame esimese “sõna”
                    // et mitte lisada tervet lauset watchlisti
                    if (s.Contains("—")) s = s.Split('—')[0].Trim();
                    if (s.Contains("|")) s = s.Split('|')[0].Trim();

                    if (!string.IsNullOrWhiteSpace(s))
                        return s.ToUpperInvariant();
                }
            }
            catch
            {
                // ignore -> proovime URL fallbacki
            }

            // 3) viimane fallback: URL query ?symbol=
            var url = Web.CoreWebView2?.Source;
            if (string.IsNullOrWhiteSpace(url)) return null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;

            var query = uri.Query;
            if (string.IsNullOrWhiteSpace(query)) return null;

            foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length != 2) continue;

                if (string.Equals(kv[0], "symbol", StringComparison.OrdinalIgnoreCase))
                {
                    var sym = Uri.UnescapeDataString(kv[1]).Trim();
                    if (string.IsNullOrWhiteSpace(sym)) return null;
                    return sym.ToUpperInvariant();
                }
            }

            return null;
        }

    }
}
