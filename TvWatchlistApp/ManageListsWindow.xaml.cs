using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using TvWatchlistApp.Data;

namespace TvWatchlistApp
{
    public partial class ManageListsWindow : Window
    {
        public ObservableCollection<ListEntry> Lists { get; } = new();

        public ManageListsWindow()
        {
            InitializeComponent();
            DataContext = this;
            Loaded += ManageListsWindow_Loaded;
        }

        private async void ManageListsWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await ReloadListsAsync();
        }

        private async Task ReloadListsAsync()
        {
            Lists.Clear();
            var lists = await Db.GetListsAsync();
            foreach (var (id, name) in lists)
            {
                Lists.Add(new ListEntry
                {
                    Id = id,
                    Name = name
                });
            }
        }

        private async void RenameList_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not ListEntry item)
                return;

            var newName = Microsoft.VisualBasic.Interaction.InputBox(
                "Uus listi nimi:",
                "Rename list",
                item.Name);

            newName = (newName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(newName))
                return;

            if (newName.Equals(item.Name, StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                await Db.RenameListAsync(item.Id, newName);
                item.Name = newName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Rename ebaõnnestus");
            }
        }

        private async void CopyList_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not ListEntry item)
                return;

            var newName = Microsoft.VisualBasic.Interaction.InputBox(
                "Uue listi nimi:",
                "Make a copy",
                item.Name + " copy");

            newName = (newName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(newName))
                return;

            try
            {
                await Db.CopyListAsync(item.Id, newName);
                await ReloadListsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Copy ebaõnnestus");
            }
        }

        private async void DeleteList_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not ListEntry item)
                return;

            var lists = await Db.GetListsAsync();
            if (lists.Count <= 1)
            {
                MessageBox.Show("Viimast listi ei saa kustutada.");
                return;
            }

            var confirm = MessageBox.Show(
                $"Kustutan listi \"{item.Name}\" jäädavalt?",
                "Delete list",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
                return;

            try
            {
                await Db.DeleteListAsync(item.Id);
                await ReloadListsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Delete ebaõnnestus");
            }
        }

        public sealed class ListEntry : System.ComponentModel.INotifyPropertyChanged
        {
            private long _id;
            private string _name = "";

            public long Id
            {
                get => _id;
                set
                {
                    if (_id == value) return;
                    _id = value;
                    OnPropertyChanged(nameof(Id));
                }
            }

            public string Name
            {
                get => _name;
                set
                {
                    if (_name == value) return;
                    _name = value;
                    OnPropertyChanged(nameof(Name));
                }
            }

            public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

            private void OnPropertyChanged(string propertyName)
                => PropertyChanged?.Invoke(this,
                    new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        }
    }
}
