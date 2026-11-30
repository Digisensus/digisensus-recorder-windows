using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed partial class RecorderModel
{
    private bool? launchAtLogin;

    public bool LaunchAtLogin
    {
        get => launchAtLogin ??= LoginItem.IsEnabled;
        set
        {
            if (value != LaunchAtLogin)
            {
                try
                {
                    LoginItem.Set(value);
                }
                catch (Exception error) when (LoginItem.IsRegistryFailure(error))
                {
                    log.Write($"launch at login failed: {Core.Log.Describe(error)}");
                    Message = L.T("Couldn't change the login item: {0}", error.Message);
                }
                launchAtLogin = LoginItem.IsEnabled;
            }
            Changed();
        }
    }
}
