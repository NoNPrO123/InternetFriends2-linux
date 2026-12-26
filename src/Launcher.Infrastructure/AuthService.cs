using CmlLib.Core.Auth;
using CmlLib.Core.Auth.Microsoft;
using Launcher.Core;

namespace Launcher.Infrastructure;

public sealed class AuthService
{
    private readonly JELoginHandler loginHandler;

    public MSession? Session { get; private set; }

    public AuthService(LauncherPaths paths)
    {
        Directory.CreateDirectory(paths.Root);
        loginHandler = new JELoginHandlerBuilder()
            .WithAccountManager(paths.AccountsFile)
            .Build();
    }

    public async Task<MSession?> RestoreAsync()
    {
        try
        {
            Session = await loginHandler.AuthenticateSilently();
        }
        catch
        {
            Session = null;
        }

        return Session;
    }

    public async Task<MSession> LoginInteractiveAsync(CancellationToken cancel = default)
    {
        Session = await loginHandler.AuthenticateInteractively();
        return Session;
    }

    public static MSession CreateOfflineSession(string nickname) => MSession.CreateOfflineSession(nickname);
}
