using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using AgentVsix.Agent;

namespace AgentVsix.Dialogs
{
    public partial class ConfirmDiffWindow : Window
    {
        public bool AlwaysApprove => AlwaysApproveBox.IsChecked == true;

        public ConfirmDiffWindow(string filePath, string oldContent, string newContent)
        {
            InitializeComponent();
            FilePathText.Text = "即将修改文件: " + filePath;

            var diffLines = DiffUtil.ComputeDiff(oldContent, newContent);
            var doc = new FlowDocument();

            foreach (var (kind, line) in diffLines)
            {
                var para = new Paragraph { Margin = new Thickness(0) };
                Brush brush;
                string prefix;
                switch (kind)
                {
                    case '+':
                        brush = Brushes.Green;
                        prefix = "+ ";
                        break;
                    case '-':
                        brush = Brushes.Red;
                        prefix = "- ";
                        break;
                    case '!':
                        brush = Brushes.DarkOrange;
                        prefix = "";
                        break;
                    default:
                        brush = Brushes.Black;
                        prefix = "  ";
                        break;
                }
                para.Inlines.Add(new Run(prefix + line) { Foreground = brush });
                doc.Blocks.Add(para);
            }

            DiffBox.Document = doc;
        }

        private void OnApproveClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void OnRejectClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
