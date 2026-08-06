using System.Windows;

namespace AgentVsix.Dialogs
{
    public partial class ProviderEditWindow : Window
    {
        /// <summary>保存成功后，这里是新建/编辑后的结果；取消则为 null。</summary>
        internal ModelProvider Result { get; private set; }

        // 编辑已有登录模式提供商时，密码框里不回填明文密码（避免明文停留在界面上太久），
        // 只有用户主动改动了密码框才会覆盖原密码；这里记一下原密码用于"没改就保留原值"。
        private string _existingPassword = "";
        private string _existingApiKey = "";

        internal ProviderEditWindow(ModelProvider existing)
        {
            InitializeComponent();

            if (existing != null)
            {
                Title = "编辑模型提供商";
                NameBox.Text = existing.Name;

                if (existing.AuthMode == ProviderAuthMode.LoginToken)
                {
                    LoginModeRadio.IsChecked = true;
                    LoginUrlBox.Text = existing.LoginUrl;
                    ChatUrlBox.Text = existing.ChatUrl;
                    UsernameBox.Text = existing.Username;
                    _existingPassword = existing.Password ?? "";
                    LoginPasswordBox.Password = _existingPassword;
                }
                else
                {
                    ApiKeyModeRadio.IsChecked = true;
                    BaseUrlBox.Text = existing.BaseUrl;
                    ModelBox.Text = existing.Model;
                    _existingApiKey = existing.ApiKey ?? "";
                    ApiKeyBox.Password = _existingApiKey;
                }
            }
            else
            {
                Title = "新增模型提供商";
                BaseUrlBox.Text = "https://api.openai.com/v1";
            }

            UpdatePanelVisibility();
        }

        private void OnAuthModeChanged(object sender, RoutedEventArgs e)
        {
            UpdatePanelVisibility();
        }

        private void UpdatePanelVisibility()
        {
            // 构造函数里 InitializeComponent 完成前，事件可能先触发一次，这里做个空检查兜底。
            if (ApiKeyPanel == null || LoginPanel == null) return;

            bool isLogin = LoginModeRadio.IsChecked == true;
            ApiKeyPanel.Visibility = isLogin ? Visibility.Collapsed : Visibility.Visible;
            LoginPanel.Visibility = isLogin ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            string name = NameBox.Text?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show("名称不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool isLogin = LoginModeRadio.IsChecked == true;

            if (isLogin)
            {
                string loginUrl = LoginUrlBox.Text?.Trim();
                string chatUrl = ChatUrlBox.Text?.Trim();
                string username = UsernameBox.Text?.Trim();
                string password = LoginPasswordBox.Password;

                if (string.IsNullOrEmpty(loginUrl) || string.IsNullOrEmpty(chatUrl) || string.IsNullOrEmpty(username))
                {
                    MessageBox.Show("登录地址、聊天地址、账号都不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                Result = new ModelProvider
                {
                    Name = name,
                    AuthMode = ProviderAuthMode.LoginToken,
                    LoginUrl = loginUrl,
                    ChatUrl = chatUrl,
                    Username = username,
                    Password = password
                };
            }
            else
            {
                string baseUrl = BaseUrlBox.Text?.Trim();
                string model = ModelBox.Text?.Trim();

                if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(model))
                {
                    MessageBox.Show("Base URL、Model 都不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                Result = new ModelProvider
                {
                    Name = name,
                    AuthMode = ProviderAuthMode.ApiKey,
                    BaseUrl = baseUrl,
                    ApiKey = ApiKeyBox.Password,
                    Model = model
                };
            }

            DialogResult = true;
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
