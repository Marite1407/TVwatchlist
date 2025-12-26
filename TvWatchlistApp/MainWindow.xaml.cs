using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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

            await ReloadListsAsync();

            // vali esimene list automaatselt
            if (ListPicker.Items.Count > 0 && ListPicker.SelectedIndex < 0)
                ListPicker.SelectedIndex = 0;

            NavigateToSymbol("NASDAQ:NVDA");
        }

        private async Task ReloadListsAsync()
        {
            var lists = await Db.GetListsAsync();
            var vm = lists.Select(x => new ListItemVm { Id = x.id, Name = x.name }).ToList();

            ListPicker.ItemsSource = vm;
        }

        private async void ListPicker_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (ListPicker.SelectedItem is not ListItemVm li) return;

            _activeListId = li.Id;
            await ReloadWatchlistAsync();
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
            if (_activeListId == 0)
            {
                Watchlist.ItemsSource = null;
                return;
            }

            var symbols = await Db.GetSymbolsForListAsync(_activeListId);

            // kui sa tahad “EXCHANGE:SYMBOL”, siis hoia DB-s see kujul ja ära “lõika maha”
            var clean = symbols
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => NormalizeSymbol(s))
                .Distinct()
                .ToList();

            Watchlist.ItemsSource = clean;
        }

        private async void Add_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_activeListId == 0)
                {
                    MessageBox.Show("Vali enne list.");
                    return;
                }

                var raw = await GetSymbolFromWebAsync();
                var sym = NormalizeSymbol(raw);

                if (string.IsNullOrWhiteSpace(sym))
                {
                    MessageBox.Show("Ei saanud sümbolit kätte. Ava enne chart.");
                    return;
                }

                var added = await Db.AddSymbolToListAsync(_activeListId, sym);
                if (!added)
                {
                    MessageBox.Show("See sümbol on selles listis juba olemas.");
                    return;
                }

                await ReloadWatchlistAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Lisa ebaõnnestus");
            }
        }

        private async void CreateList_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // lihtne prompt (kui tahad, teeme hiljem ilusa dialoogi)
                var name = Microsoft.VisualBasic.Interaction.InputBox("Uue listi nimi:", "Uus list", "Minu list");
                name = (name ?? "").Trim();
                if (string.IsNullOrWhiteSpace(name)) return;

                await Db.CreateListAsync(name);
                await ReloadListsAsync();

                // vali uus list
                var items = (List<ListItemVm>)ListPicker.ItemsSource;
                var created = items.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (created != null)
                    ListPicker.SelectedItem = created;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Listi loomine ebaõnnestus");
            }
        }


        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0)
            {
                MessageBox.Show("Vali enne list.");
                return;
            }

            var selected = Watchlist.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selected))
            {
                MessageBox.Show("Vali vasakult sümbol, mida kustutada.");
                return;
            }

            await Db.RemoveSymbolFromListAsync(_activeListId, NormalizeSymbol(selected));
            await ReloadWatchlistAsync();
        }


        private async void Watchlist_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = Watchlist.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selected)) return;

            NavigateToSymbol(NormalizeSymbol(selected));
            await Task.CompletedTask; // “dummy”, et meetod jääks async
        }

        private long _activeListId = 0;
        private sealed class ListItemVm
        {
            public long Id { get; set; }
            public string Name { get; set; } = "";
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
