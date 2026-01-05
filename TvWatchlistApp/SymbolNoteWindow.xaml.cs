using System.Windows;

namespace TvWatchlistApp
{
    public partial class SymbolNoteWindow : Window
    {
        public string Symbol { get; }
        public string Note { get; private set; } = "";

        public SymbolNoteWindow(string symbol, string? existingNote)
        {
            InitializeComponent();

            Symbol = symbol;
            TitleText.Text = symbol;
            NoteTextBox.Text = existingNote ?? "";
        }

        private void NoteTextBox_Loaded(object sender, RoutedEventArgs e)
        {
            NoteTextBox.Focus();
            NoteTextBox.CaretIndex = NoteTextBox.Text.Length;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Note = NoteTextBox.Text ?? "";
            DialogResult = true;
            Close();
        }
    }
}
