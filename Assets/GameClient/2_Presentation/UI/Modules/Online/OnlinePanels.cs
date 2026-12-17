using System;
using System.Linq;
using System.Threading.Tasks;
using Game.GamePlay.Online;
using UnityEngine;

namespace Game.UI
{
    internal static class OnlinePanelFeedback
    {
        public static void Show(string message) => UIManager.Instance.Open<MessageBoxModule>(new MessageBoxModel
        {
            Title = "联机提示", Content = message, ConfirmText = "确定"
        });

        public static async Task RunAsync(Task request, Func<bool> stillVisible)
        {
            try { await request; }
            catch (OperationCanceledException) { }
            catch (OnlineRequestException ex)
            {
                if (stillVisible())
                    Show(ex.Message);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (stillVisible())
                    Show("联机操作失败，请检查 Console。");
            }
        }
    }

    [UIPanel(ViewAddress = "LoginPanel", Layer = UILayer.Window)]
    public sealed class OnlineLoginModule : UIModule<LoginView, LoginModel>
    {
        private OnlineSession _session;
        private LocalTestAccounts.Entry[] _testAccounts;

        protected override void OnCreate()
        {
            if (View.TestLoginBtn) View.TestLoginBtn.onClick.AddListener(LoginSelected);
            View.LoginBtn.onClick.AddListener(Login);
            View.RegisterBtn.onClick.AddListener(ShowRegister);
        }

        protected override void OnShow(object data)
        {
            _session = (OnlineSession)data;
            _session.Changed += RefreshButtons;
            if (View.TestAccounts && View.TestLoginBtn)
            {
                _testAccounts = _session.IsLocalTestServer ? LocalTestAccounts.Load() : Array.Empty<LocalTestAccounts.Entry>();
                View.TestAccounts.ClearOptions();
                View.TestAccounts.AddOptions(_testAccounts.Select(a => $"{a.slot}   {a.username}").ToList());
                View.TestAccounts.transform.parent.gameObject.SetActive(_testAccounts.Length > 0);
            }
            RefreshButtons();
        }

        private void LoginSelected()
        {
            int index = View.TestAccounts.value;
            if (_session?.IsLocalTestServer != true || _testAccounts == null || (uint)index >= _testAccounts.Length) return;
            var entry = _testAccounts[index];
            Submit(entry.username, entry.password);
        }

        private void Login() => Submit(View.AccountInput.text.Trim(), View.PasswordInput.text);

        private async void Submit(string username, string password)
        {
            var session = _session;
            if (session == null || session.Busy) return;
            if (username.Length == 0 || password.Length == 0)
            {
                OnlinePanelFeedback.Show("请输入账号和密码。");
                return;
            }
            View.PasswordInput.SetTextWithoutNotify(string.Empty);
            await OnlinePanelFeedback.RunAsync(session.LoginAsync(username, password),
                () => IsVisible && ReferenceEquals(_session, session));
        }

        private void ShowRegister()
        {
            if (_session == null || _session.Busy) return;
            var session = _session;
            UIManager.Instance.Close<OnlineLoginModule>();
            UIManager.Instance.Open<OnlineRegisterModule>(session);
        }

        private void RefreshButtons()
        {
            if (_session == null) return;
            View.LoginBtn.interactable = !_session.Busy;
            if (View.TestAccounts) View.TestAccounts.interactable = !_session.Busy;
            if (View.TestLoginBtn) View.TestLoginBtn.interactable = !_session.Busy;
            View.RegisterBtn.interactable = !_session.Busy;
        }

        protected override void OnHide() => Detach();

        protected override void OnRemove()
        {
            if (View.TestLoginBtn) View.TestLoginBtn.onClick.RemoveListener(LoginSelected);
            View.LoginBtn.onClick.RemoveListener(Login);
            View.RegisterBtn.onClick.RemoveListener(ShowRegister);
            Detach();
            base.OnRemove();
        }

        private void Detach()
        {
            if (_session != null)
                _session.Changed -= RefreshButtons;
            _testAccounts = null;
            _session = null;
        }
    }

    [UIPanel(ViewAddress = "RegisterPanel", Layer = UILayer.Window)]
    public sealed class OnlineRegisterModule : UIModule<RegisterView, RegisterModel>
    {
        private OnlineSession _session;

        protected override void OnCreate()
        {
            View.EmailInput.transform.parent.gameObject.SetActive(false);
            View.ConfirmBtn.onClick.AddListener(Register);
            View.BackBtn.onClick.AddListener(Back);
        }

        protected override void OnShow(object data)
        {
            _session = (OnlineSession)data;
            _session.Changed += RefreshButtons;
            RefreshButtons();
        }

        private async void Register()
        {
            var session = _session;
            if (session == null || session.Busy) return;
            var username = View.AccountInput.text.Trim();
            var password = View.PasswordInput.text;
            if (username.Length < 3 || password.Length < 12 || password != View.RepeatInput.text)
            {
                OnlinePanelFeedback.Show("账号至少 3 位，密码至少 12 位，两次密码应一致。");
                return;
            }
            View.PasswordInput.SetTextWithoutNotify(string.Empty);
            View.RepeatInput.SetTextWithoutNotify(string.Empty);
            await OnlinePanelFeedback.RunAsync(RegisterAndReturn(session, username, password),
                () => IsVisible && ReferenceEquals(_session, session));
        }

        private async Task RegisterAndReturn(OnlineSession session, string username, string password)
        {
            await session.RegisterAsync(username, password);
            if (!IsVisible || !ReferenceEquals(_session, session)) return;
            Back();
            OnlinePanelFeedback.Show("注册成功，可以登录。");
        }

        private void Back()
        {
            if (_session == null || _session.Busy) return;
            var session = _session;
            UIManager.Instance.Close<OnlineRegisterModule>();
            UIManager.Instance.Open<OnlineLoginModule>(session);
        }

        private void RefreshButtons()
        {
            if (_session == null) return;
            View.ConfirmBtn.interactable = !_session.Busy;
            View.BackBtn.interactable = !_session.Busy;
        }

        protected override void OnHide() => Detach();

        protected override void OnRemove()
        {
            View.ConfirmBtn.onClick.RemoveListener(Register);
            View.BackBtn.onClick.RemoveListener(Back);
            Detach();
            base.OnRemove();
        }

        private void Detach()
        {
            if (_session != null)
                _session.Changed -= RefreshButtons;
            _session = null;
        }
    }

    [UIPanel(ViewAddress = "MessageBoxPanel", Layer = UILayer.Window)]
    public sealed class OnlineRosterModule : UIModule<MessageBoxView, MessageBoxModel>
    {
        private OnlineSession _session;

        protected override void OnCreate()
        {
            View.ConfirmBtn.onClick.AddListener(Confirm);
            View.CancelBtn.onClick.AddListener(Logout);
        }

        protected override void OnShow(object data)
        {
            _session = (OnlineSession)data;
            _session.Changed += Refresh;
            Refresh();
        }

        private void Refresh()
        {
            var roster = _session?.Roster;
            if (roster == null) return;

            var rows = roster.Characters.Select(c => $"角色 {c.DefinitionId}    Lv.{c.Level}    经验 {c.Experience}");
            View.UpdateView(new MessageBoxModel
            {
                Title = $"角色档案 · {roster.Realm}",
                Content = $"玩家 {roster.PlayerId}\n{string.Join("\n", rows)}\n培养额度：{roster.TrainingCredits}",
                ConfirmText = _session.CanTrain ? "培养" : "刷新",
                CancelText = "退出登录"
            });
            View.ConfirmBtn.interactable = !_session.Busy;
            View.CancelBtn.interactable = !_session.Busy;
        }

        private async void Confirm()
        {
            var session = _session;
            if (session == null || session.Busy) return;
            await OnlinePanelFeedback.RunAsync(session.CanTrain ? session.TrainAsync() : session.RefreshAsync(),
                () => IsVisible && ReferenceEquals(_session, session));
        }

        private void Logout() => _session?.Logout();

        protected override void OnHide() => Detach();

        protected override void OnRemove()
        {
            View.ConfirmBtn.onClick.RemoveListener(Confirm);
            View.CancelBtn.onClick.RemoveListener(Logout);
            Detach();
            base.OnRemove();
        }

        private void Detach()
        {
            if (_session != null)
                _session.Changed -= Refresh;
            _session = null;
        }
    }
}
