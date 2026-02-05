using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TvWatchlistApp.Data;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Controls.Primitives;

namespace TvWatchlistApp
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            DataContext = this;
            Loaded += MainWindow_Loaded;
        }

        public ObservableCollection<SymbolItem> WatchlistItems { get; }
            = new ObservableCollection<SymbolItem>();

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await Db.InitAsync();
            await EnsureWebReady();

            var lists = await Db.GetListsAsync();
            if (lists.Count > 0)
            {
                _activeListId = lists[0].id;
                ActiveListNameText.Text = lists[0].name;
                await ReloadWatchlistAsync();
            }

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
            WatchlistItems.Clear();

            if (_activeListId == 0)
                return;

            var items = await Db.GetSymbolItemsForListAsync(_activeListId);

            foreach (var (symbol, note, color, displayName) in items)
            {
                var sym = NormalizeSymbol(symbol);
                if (string.IsNullOrWhiteSpace(sym))
                    continue;

                var name = string.IsNullOrWhiteSpace(displayName) ? sym : displayName;

                WatchlistItems.Add(new SymbolItem
                {
                    Symbol = sym,
                    DisplayName = name,
                    Note = note ?? "",
                    Color = color
                });
            }
        }

        private async void DeleteIcon_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true; // ära vali sümbolit ega ava charti

            if (_activeListId == 0)
                return;

            if (sender is not FrameworkElement fe)
                return;

            if (fe.DataContext is not SymbolItem item)
                return;

            await Db.RemoveSymbolFromListAsync(_activeListId, item.Symbol);

            // eemalda kohe UI-st (kiirem kui Reload)
            WatchlistItems.Remove(item);
        }

        private async void Symbol_AddNote_Click(object sender, RoutedEventArgs e)
        {
            if (Watchlist.SelectedItem is not SymbolItem item)
                return;

            var win = new SymbolNoteWindow(item.Symbol, item.Note)
            {
                Owner = this
            };

            if (win.ShowDialog() == true)
            {
                var newNote = win.Note ?? "";

                await Db.UpdateSymbolNoteAsync(item.Symbol, newNote);

                // 🔥 SEE PANEB IKONI ILMUMA / KADUMA
                item.Note = newNote;
            }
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

                var lookup = await GetSymbolFromWebAsync();
                if (lookup == null || string.IsNullOrWhiteSpace(lookup.Symbol))
                {
                    MessageBox.Show("Ei saanud sümbolit kätte. Ava enne chart.");
                    return;
                }

                var added = await Db.AddSymbolToListAsync(_activeListId, lookup.Symbol);
                if (!added)
                {
                    MessageBox.Show("See sümbol on selles listis juba olemas.");
                    return;
                }

                await Db.UpdateSymbolDisplayNameAsync(lookup.Symbol, lookup.DisplayName);

                await ReloadWatchlistAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Lisa ebaõnnestus");
            }
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0)
            {
                MessageBox.Show("Vali enne list.");
                return;
            }

            if (Watchlist.SelectedItem is not SymbolItem item)
                return;

            await Db.RemoveSymbolFromListAsync(
                _activeListId,
                item.Symbol);

            await ReloadWatchlistAsync();
        }

        private async void Symbol_RemoveFromList_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0)
                return;

            if (Watchlist.SelectedItem is not SymbolItem item)
                return;

            if (MessageBox.Show(
                $"Eemaldan sümboli {item.Symbol} sellest watchlistist?",
                "Confirm",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            await Db.RemoveSymbolFromListAsync(
                _activeListId,
                item.Symbol);

            await ReloadWatchlistAsync();
        }

        private void Watchlist_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Watchlist.SelectedItem is not SymbolItem item)
                return;

            NavigateToSymbol(item.Symbol);
        }

        private long _activeListId = 0;
        private sealed class ListItemVm
        {
            public long Id { get; set; }
            public string Name { get; set; } = "";
        }
        private sealed class ExportListDto
        {
            public string Name { get; set; } = "";
            public List<string> Symbols { get; set; } = new();
        }

        private async void NoteIcon_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;

            if (sender is not FrameworkElement fe)
                return;

            if (fe.DataContext is not SymbolItem item)
                return;

            var win = new SymbolNoteWindow(item.Symbol, item.Note)
            {
                Owner = this
            };

            if (win.ShowDialog() == true)
            {
                var newNote = win.Note ?? "";

                await Db.UpdateSymbolNoteAsync(item.Symbol, newNote);

                // 🔥 SEE ON VÕTI
                item.Note = newNote;
            }
        }

        private async void NoteIcon_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (sender is not FrameworkElement fe)
                return;

            if (fe.DataContext is not SymbolItem item)
                return;

            var win = new SymbolNoteWindow(item.Symbol, item.Note)
            {
                Owner = this
            };

            if (win.ShowDialog() == true)
            {
                var newNote = win.Note ?? "";

                await Db.UpdateSymbolNoteAsync(item.Symbol, newNote);

                // 🔥 SEE paneb ikooni ilmuma / kaduma
                item.Note = newNote;
            }
        }

        private sealed class SymbolLookupResult
        {
            public string Symbol { get; init; } = "";
            public string DisplayName { get; init; } = "";
        }

        private async Task<SymbolLookupResult?> GetSymbolFromWebAsync()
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
                    {
                        var symbol = NormalizeSymbol(s);
                        if (string.IsNullOrWhiteSpace(symbol))
                            return null;

                        var displayName = ExtractDisplayName(s, symbol);
                        return new SymbolLookupResult
                        {
                            Symbol = symbol,
                            DisplayName = displayName
                        };
                    }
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
                    var symbol = sym.ToUpperInvariant();
                    return new SymbolLookupResult
                    {
                        Symbol = symbol,
                        DisplayName = symbol
                    };
                }
            }

            return null;
        }

        private string ExtractDisplayName(string raw, string symbol)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return symbol;

            var cleaned = raw.Trim();
            var candidate = string.Empty;

            if (cleaned.Contains("—"))
            {
                var parts = cleaned.Split('—', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                    candidate = parts[1].Trim();
            }
            else if (cleaned.Contains(" - "))
            {
                var parts = cleaned.Split(" - ", 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parts[0].Trim().Equals(symbol, StringComparison.OrdinalIgnoreCase))
                    candidate = parts[1].Trim();
            }
            else if (cleaned.Contains("|"))
            {
                var parts = cleaned.Split('|', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    var left = parts[0].Trim();
                    var right = parts[1].Trim();
                    candidate = left.Equals(symbol, StringComparison.OrdinalIgnoreCase)
                        ? right
                        : left;
                }
            }

            if (string.IsNullOrWhiteSpace(candidate))
                return symbol;

            return candidate;
        }

        // ===== LIST MENU HANDLERS (STUBS) =====

        private void ListMenuButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;

            if (btn.ContextMenu == null) return;

            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.IsOpen = true;
        }

        private async void Symbol_AddToWatchlists_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem rootMenu)
                return;

            if (Watchlist.SelectedItem is not SymbolItem item)
                return;

            rootMenu.Items.Clear();

            var lists = await Db.GetListsAsync();

            foreach (var (listId, listName) in lists)
            {
                bool contains = await Db.ListContainsSymbolAsync(
                    listId,
                    item.Symbol);

                var menuItem = new MenuItem
                {
                    Header = listName,
                    IsCheckable = true,
                    IsChecked = contains,
                    Tag = listId
                };

                menuItem.Click += async (_, __) =>
                {
                    if (menuItem.IsChecked)
                    {
                        await Db.AddSymbolToListAsync(listId, item.Symbol);
                    }
                    else
                    {
                        await Db.RemoveSymbolFromListAsync(listId, item.Symbol);
                    }

                    // kui kasutaja muutis aktiivset listi
                    if (listId == _activeListId)
                    {
                        await ReloadWatchlistAsync();
                        Watchlist.SelectedIndex = -1;
                    }
                };
                rootMenu.Items.Add(menuItem);
            }
        }

        private async void ListContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            await RebuildListsMenuAsync();
        }

        private async void CreateList_Click(object sender, RoutedEventArgs e)
        {
            var name = Microsoft.VisualBasic.Interaction.InputBox(
                "Uue listi nimi:",
                "Create new list",
                "Minu list");

            name = (name ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name)) return;

            await Db.CreateListAsync(name);

            // TODO: tee uus list aktiivseks
        }
        private async void RenameList_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0)
            {
                MessageBox.Show("Ühtegi listi pole valitud.");
                return;
            }

            var currentName = ActiveListNameText.Text;

            var newName = Microsoft.VisualBasic.Interaction.InputBox(
                "Uus listi nimi:",
                "Rename list",
                currentName);

            newName = (newName ?? "").Trim();

            if (string.IsNullOrWhiteSpace(newName))
                return;

            if (newName.Equals(currentName, StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                await Db.RenameListAsync(_activeListId, newName);

                ActiveListNameText.Text = newName;

                // värskenda My lists
                await RebuildListsMenuAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Rename ebaõnnestus");
            }
        }

        private async void CopyList_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0)
            {
                MessageBox.Show("Ühtegi listi pole valitud.");
                return;
            }

            var sourceName = ActiveListNameText.Text;

            var newName = Microsoft.VisualBasic.Interaction.InputBox(
                "Uue listi nimi:",
                "Make a copy",
                sourceName + " copy");

            newName = (newName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(newName)) return;

            try
            {
                var newId = await Db.CopyListAsync(_activeListId, newName);

                _activeListId = newId;
                ActiveListNameText.Text = newName;

                await ReloadWatchlistAsync();
                await RebuildListsMenuAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Copy ebaõnnestus");
            }
        }

        private void ShareList_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Share list pole veel implementeeritud.");
        }

        private void AddAlertOnList_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Alerti lisamine listile pole veel implementeeritud.");
        }

        private void AddSection_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Sektsioonide lisamine pole veel implementeeritud.");
        }

        private async void ClearList_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0) return;

            if (MessageBox.Show("Tühjendan kogu listi?",
                "Confirm",
                MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            await Db.ClearListAsync(_activeListId);
            await ReloadWatchlistAsync();
        }

        private async void DeleteList_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0)
                return;

            var lists = await Db.GetListsAsync();

            if (lists.Count <= 1)
            {
                MessageBox.Show("Viimast listi ei saa kustutada.");
                return;
            }

            var name = ActiveListNameText.Text;

            if (MessageBox.Show(
                $"Kustutan listi \"{name}\" jäädavalt?",
                "Delete list",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            await Db.DeleteListAsync(_activeListId);

            // vali järgmine list (esimene, mis pole kustutatud)
            var next = lists.First(l => l.id != _activeListId);

            _activeListId = next.id;
            ActiveListNameText.Text = next.name;

            await ReloadWatchlistAsync();
            await RebuildListsMenuAsync();
        }

        private async void ImportList_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "JSON (*.json)|*.json"
            };

            if (dlg.ShowDialog() != true)
                return;

            try
            {
                var json = await File.ReadAllTextAsync(dlg.FileName);
                var dto = JsonSerializer.Deserialize<ExportListDto>(json);

                if (dto == null || dto.Symbols.Count == 0)
                {
                    MessageBox.Show("Fail on vigane või tühi.");
                    return;
                }

                // lahenda nime konflikt
                var baseName = (dto.Name ?? "Imported list").Trim();
                var name = baseName;

                var existing = await Db.GetListsAsync();
                var names = existing.Select(l => l.name).ToHashSet(StringComparer.OrdinalIgnoreCase);

                if (names.Contains(name))
                    name = baseName + " (import)";

                // loo uus list
                var newListId = await Db.CreateListAsync(name);

                // lisa sümbolid
                foreach (var s in dto.Symbols)
                {
                    var sym = NormalizeSymbol(s);
                    if (!string.IsNullOrWhiteSpace(sym))
                        await Db.AddSymbolToListAsync(newListId, sym);
                }

                // tee aktiivseks
                _activeListId = newListId;
                ActiveListNameText.Text = name;

                await ReloadWatchlistAsync();
                await RebuildListsMenuAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Import ebaõnnestus");
            }
        }

        private async void ManageLists_Click(object sender, RoutedEventArgs e)
        {
            var win = new ManageListsWindow()
            {
                Owner = this
            };

            win.ShowDialog();

            await EnsureActiveListAsync();
            await ReloadWatchlistAsync();
            await RebuildListsMenuAsync();
        }

        private async void ExportList_Click(object sender, RoutedEventArgs e)
        {
            if (_activeListId == 0)
                return;

            var symbols = await Db.GetSymbolsForListAsync(_activeListId);
            if (symbols.Count == 0)
            {
                MessageBox.Show("List on tühi.");
                return;
            }

            var dto = new ExportListDto
            {
                Name = ActiveListNameText.Text,
                Symbols = symbols
            };

            var json = JsonSerializer.Serialize(dto, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON (*.json)|*.json",
                FileName = dto.Name + ".json"
            };

            if (dlg.ShowDialog() != true)
                return;

            await File.WriteAllTextAsync(dlg.FileName, json);
        }

        private async Task RebuildListsMenuAsync()
        {
            ListsRootMenu.Items.Clear();

            var lists = await Db.GetListsAsync();

            foreach (var (id, name) in lists)
            {
                var item = new MenuItem
                {
                    Header = name,
                    IsCheckable = true,
                    IsChecked = id == _activeListId,
                    Tag = id
                };

                item.Click += async (_, __) =>
                {
                    _activeListId = (long)item.Tag;
                    ActiveListNameText.Text = name;
                    await ReloadWatchlistAsync();
                };

                ListsRootMenu.Items.Add(item);
            }
        }

        private async Task EnsureActiveListAsync()
        {
            var lists = await Db.GetListsAsync();
            if (lists.Count == 0)
            {
                _activeListId = 0;
                ActiveListNameText.Text = "Watchlist";
                return;
            }

            var active = lists.FirstOrDefault(l => l.id == _activeListId);
            if (active.id == 0)
            {
                active = lists[0];
                _activeListId = active.id;
            }

            ActiveListNameText.Text = active.name;
        }
        private async void Watchlist_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete)
                return;

            if (_activeListId == 0)
                return;

            if (Watchlist.SelectedItem is not SymbolItem item)
            {
                MessageBox.Show("Vali vasakult sümbol, mida kustutada.");
                return;
            }

            await Db.RemoveSymbolFromListAsync(
                _activeListId,
                item.Symbol);

            await ReloadWatchlistAsync();

            e.Handled = true;
        }
        private void Watchlist_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListBox listBox)
                return;

            var element = e.OriginalSource as DependencyObject;
            while (element != null && element is not ListBoxItem)
                element = VisualTreeHelper.GetParent(element);

            if (element is ListBoxItem item)
            {
                item.IsSelected = true;
                item.Focus();
            }
        }

        private void FlagButton_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is not Button button || button.ContextMenu == null)
                return;

            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.Placement = PlacementMode.Bottom;
            button.ContextMenu.IsOpen = true;
        }

        private async void FlagColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem menuItem)
                return;

            if (menuItem.DataContext is not SymbolItem item)
                return;

            if (menuItem.Tag is not string tag || !int.TryParse(tag, out var color))
                return;

            item.Color = color;
            await Db.UpdateSymbolColorAsync(item.Symbol, color);
        }
        public sealed class SymbolItem : System.ComponentModel.INotifyPropertyChanged
        {
            private string _symbol = "";
            private string _displayName = "";
            private string _note = "";
            private int _color = 0; // 0 = none

            public string Symbol
            {
                get => _symbol;
                set
                {
                    if (_symbol == value) return;
                    _symbol = value;
                    OnPropertyChanged(nameof(Symbol));
                }
            }

            public string DisplayName
            {
                get => _displayName;
                set
                {
                    if (_displayName == value) return;
                    _displayName = value;
                    OnPropertyChanged(nameof(DisplayName));
                }
            }

            public string Note
            {
                get => _note;
                set
                {
                    if (_note == value) return;
                    _note = value;
                    OnPropertyChanged(nameof(Note));
                }
            }

            public int Color
            {
                get => _color;
                set
                {
                    if (_color == value) return;
                    _color = value;
                    OnPropertyChanged(nameof(Color));
                }
            }

            public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

            private void OnPropertyChanged(string propertyName)
                => PropertyChanged?.Invoke(
                    this,
                    new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        }
    }
}
