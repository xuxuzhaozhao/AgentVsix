using System.Windows;

namespace AgentVsix.Dialogs
{
    public partial class ProviderEditWindow : Window
    {
        /// <summary>保存成功后，这里是新建/编辑后的结果；取消则为 null。</summary>
        internal ModelProvider Result { get; private set; }

        internal ProviderEditWindow(ModelProvider existing)
        {
            InitializeComponent();

            if (existing != null)
            {
                Title = "编辑模型提供商";
                NameBox.Text = existing.Name;
                BaseUrlBox.Text = existing.BaseUrl;
                ApiKeyBox.Password = existing.ApiKey;
                ModelBox.Text = existing.Model;
            }
            else
            {
                Title = "新增模型提供商";
                BaseUrlBox.Text = "https://api.openai.com/v1";
            }
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            string name = NameBox.Text?.Trim();
            string baseUrl = BaseUrlBox.Text?.Trim();
            string model = ModelBox.Text?.Trim();

            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(model))
            {
                MessageBox.Show("名称、Base URL、Model 都不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Result = new ModelProvider
            {
                Name = name,
                BaseUrl = baseUrl,
                ApiKey = ApiKeyBox.Password,
                Model = model
            };
            DialogResult = true;
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
