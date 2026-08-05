using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgentVsix.Agent;
using AgentVsix.Dialogs;
using Microsoft.VisualStudio.Shell;

namespace AgentVsix
{
    public partial class AgentToolWindowControl : UserControl
    {
        private readonly AgentVsixPackage _package;

        private readonly ObservableCollection<ChatSession> _sessions = new ObservableCollection<ChatSession>();
        private readonly ObservableCollection<ModelProvider> _providers = new ObservableCollection<ModelProvider>();

        private ChatSession CurrentSession => SessionCombo.SelectedItem as ChatSession;
        private ModelProvider CurrentProvider => ProviderCombo.SelectedItem as ModelProvider;

        // 流式输出时，当前正在被追加文本的那一条"assistant"气泡；工具被调用或本轮生成结束就清空。
        private ChatItem _activeAssistantItem;

        private bool _isRunning;
        private bool _isLoadingUi;

        public AgentToolWindowControl(AgentVsixPackage package)
        {
            InitializeComponent();
            _package = package;

            SessionCombo.ItemsSource = _sessions;
            ProviderCombo.ItemsSource = _providers;

            LoadProvidersFromOptions();
            LoadThemeFromOptions();
            NewSession();
        }

        // ============ 会话管理 ============

        private void NewSession()
        {
            var session = new ChatSession();
            _sessions.Add(session);
            SessionCombo.SelectedItem = session;
        }

        private void OnNewSessionClick(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            NewSession();
        }

        private void OnDeleteSessionClick(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            var current = CurrentSession;
            if (current == null) return;

            _sessions.Remove(current);
            if (_sessions.Count == 0)
            {
                NewSession();
            }
            else
            {
                SessionCombo.SelectedIndex = _sessions.Count - 1;
            }
        }

        private void OnSessionSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _activeAssistantItem = null;
            var session = CurrentSession;
            ChatItems.ItemsSource = session?.Items;
        }

        // ============ 模型提供商管理 ============

        private void LoadProvidersFromOptions()
        {
            _isLoadingUi = true;
            var options = _package?.GetOptions();
            _providers.Clear();
            if (options != null)
            {
                foreach (var p in options.GetProviders())
                {
                    _providers.Add(p);
                }
            }
            RefreshProviderHint();

            if (_providers.Count > 0)
            {
                var selected = _providers.FirstOrDefault(p => p.Name == options?.SelectedProviderName) ?? _providers[0];
                ProviderCombo.SelectedItem = selected;
            }
            _isLoadingUi = false;
        }

        private void RefreshProviderHint()
        {
            ProviderHintText.Visibility = _providers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PersistProviders()
        {
            var options = _package?.GetOptions();
            if (options == null) return;

            options.SetProviders(_providers);
            options.SelectedProviderName = CurrentProvider?.Name ?? "";
            options.SaveSettingsToStorage();
        }

        private void OnProviderSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingUi) return;
            PersistProviders();
        }

        private void OnAddProviderClick(object sender, RoutedEventArgs e)
        {
            var dlg = new ProviderEditWindow(null);
            if (dlg.ShowDialog() == true && dlg.Result != null)
            {
                _providers.Add(dlg.Result);
                RefreshProviderHint();
                ProviderCombo.SelectedItem = dlg.Result;
                PersistProviders();
            }
        }

        private void OnEditProviderClick(object sender, RoutedEventArgs e)
        {
            var existing = CurrentProvider;
            if (existing == null)
            {
                MessageBox.Show("先在上面选一个提供商再编辑。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new ProviderEditWindow(existing);
            if (dlg.ShowDialog() == true && dlg.Result != null)
            {
                int index = _providers.IndexOf(existing);
                _providers[index] = dlg.Result;
                ProviderCombo.SelectedItem = dlg.Result;
                PersistProviders();
            }
        }

        private void OnDeleteProviderClick(object sender, RoutedEventArgs e)
        {
            var existing = CurrentProvider;
            if (existing == null) return;

            _providers.Remove(existing);
            RefreshProviderHint();
            if (_providers.Count > 0)
            {
                ProviderCombo.SelectedIndex = 0;
            }
            PersistProviders();
        }

        // ============ 设置齿轮 / 主题 ============

        private void OnSettingsGearClick(object sender, RoutedEventArgs e)
        {
            SettingsPopup.IsOpen = !SettingsPopup.IsOpen;
        }

        private void LoadThemeFromOptions()
        {
            _isLoadingUi = true;
            bool dark = _package?.GetOptions()?.DarkTheme ?? false;
            LightThemeRadio.IsChecked = !dark;
            DarkThemeRadio.IsChecked = dark;
            ApplyTheme(dark);
            _isLoadingUi = false;
        }

        private void OnThemeChanged(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;

            bool dark = DarkThemeRadio.IsChecked == true;
            ApplyTheme(dark);

            var options = _package?.GetOptions();
            if (options == null) return;
            options.DarkTheme = dark;
            options.SaveSettingsToStorage();
        }

        private void ApplyTheme(bool dark)
        {
            SetBrush("BgBrush", dark ? "#1E1E1C" : "#FAF9F5");
            SetBrush("SurfaceBrush", dark ? "#2A2A28" : "#FFFFFF");
            SetBrush("UserBubbleBrush", dark ? "#33322E" : "#F0EEE6");
            SetBrush("ToolBoxBrush", dark ? "#282826" : "#F5F4F0");
            SetBrush("ToolBorderBrush", dark ? "#3D3D39" : "#E5E4DF");
            SetBrush("TextPrimaryBrush", dark ? "#EDEBE4" : "#3D3D3A");
            SetBrush("TextSecondaryBrush", dark ? "#9C9A8E" : "#8A8778");
            SetBrush("ErrorBgBrush", dark ? "#3A2422" : "#FBEAE9");
            SetBrush("BorderBrush2", dark ? "#3D3D39" : "#E5E4DF");
        }

        private void SetBrush(string key, string hex)
        {
            try
            {
                var conv = ColorConverter.ConvertFromString(hex);
                if (!(conv is Color color)) return;

                if (Resources[key] is SolidColorBrush brush)
                {
                    // 如果对象已被冻结(只读)，不能直接修改它的属性；替换为新的可写刷子
                    if (brush.IsFrozen)
                    {
                        Resources[key] = new SolidColorBrush(color);
                    }
                    else
                    {
                        brush.Color = color;
                    }
                }
                else
                {
                    Resources[key] = new SolidColorBrush(color);
                }
            }
            catch
            {
                // 忽略解析失败或其他问题，保持现有资源不变
            }
        }

        // ============ 复制消息 ============

        private void OnCopyMessageClick(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ChatItem item && !string.IsNullOrEmpty(item.Text))
            {
                try { Clipboard.SetText(item.Text); }
                catch { /* 剪贴板偶尔被别的程序占用，忽略即可，不值得为此打断用户 */ }
            }
        }

        // ============ 发送 / Agent 主循环 ============

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                _ = SendCurrentInputAsync();
                e.Handled = true;
            }
        }

        private void OnSendClick(object sender, RoutedEventArgs e)
        {
            _ = SendCurrentInputAsync();
        }

        private async Task SendCurrentInputAsync()
        {
            if (_isRunning) return;

            string userText = InputBox.Text?.Trim();
            if (string.IsNullOrEmpty(userText)) return;

            var session = CurrentSession;
            if (session == null) return;

            var provider = CurrentProvider;
            if (provider == null || string.IsNullOrWhiteSpace(provider.BaseUrl) || string.IsNullOrWhiteSpace(provider.Model))
            {
                AppendLine(session, "system", "请先点右上角齿轮，新增并选中一个模型提供商后再发送。");
                return;
            }

            var options = _package?.GetOptions();
            if (options == null) return;

            InputBox.Clear();
            AppendLine(session, "user", userText);
            session.History.Add(new Newtonsoft.Json.Linq.JObject { ["role"] = "user", ["content"] = userText });

            if (!session.HasUserMessage)
            {
                session.HasUserMessage = true;
                session.Title = userText.Length > 14 ? userText.Substring(0, 14) + "…" : userText;
                SessionCombo.Items.Refresh();
            }

            _isRunning = true;
            SendButton.IsEnabled = false;
            _activeAssistantItem = null;
            try
            {
                var engine = new AgentEngine(options, (path, oldC, newC) => ConfirmChangeAsync(session, path, oldC, newC));
                engine.Step += (s, e) => OnAgentStep(session, e);

                using (var client = new OpenAiClient(provider.BaseUrl, provider.ApiKey, provider.Model))
                {
                    await engine.RunAsync(client, session.History);
                }
            }
            catch (Exception ex)
            {
                AppendLine(session, "error", ex.Message);
            }
            finally
            {
                _activeAssistantItem = null;
                _isRunning = false;
                SendButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// 传给 AgentEngine 的确认回调：在写文件 / 替换前弹出 diff 窗口，等待用户点击批准或拒绝。
        /// "本次会话不再询问" 的开关是挂在具体这个 ChatSession 上的，切到别的会话不会继承。
        /// </summary>
        private async Task<bool> ConfirmChangeAsync(ChatSession session, string filePath, string oldContent, string newContent)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

            if (session.AutoApproveChanges)
            {
                return true;
            }

            var dialog = new ConfirmDiffWindow(filePath, oldContent, newContent);
            bool? result = dialog.ShowDialog();
            if (dialog.AlwaysApprove)
            {
                session.AutoApproveChanges = true;
            }
            return result == true;
        }

        private void OnAgentStep(ChatSession session, AgentStepEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                bool isCurrent = ReferenceEquals(session, CurrentSession);

                switch (e.Kind)
                {
                    case "assistant_delta":
                        if (_activeAssistantItem == null || !ReferenceEquals(_activeAssistantItem, session.Items.LastOrDefault()))
                        {
                            _activeAssistantItem = new ChatItem { Role = "assistant", Text = "" };
                            session.Items.Add(_activeAssistantItem);
                        }
                        _activeAssistantItem.Text += e.Text;
                        if (isCurrent) ChatScroll.ScrollToBottom();
                        break;

                    case "assistant_final":
                        _activeAssistantItem = null;
                        break;

                    case "tool_call":
                        _activeAssistantItem = null;
                        AppendLine(session, "tool_call", e.Text);
                        break;

                    case "tool_result":
                        AppendLine(session, "tool_result", e.Text);
                        break;

                    case "error":
                        _activeAssistantItem = null;
                        AppendLine(session, "error", e.Text);
                        break;
                }
            });
        }

        private void AppendLine(ChatSession session, string role, string text)
        {
            session.Items.Add(new ChatItem { Role = role, Text = text });
            if (ReferenceEquals(session, CurrentSession))
            {
                ChatScroll.ScrollToBottom();
            }
        }
    }
}
