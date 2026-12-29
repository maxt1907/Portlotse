namespace Portlotse.App.Services;

/// <summary>Lets pages end or restart the app.</summary>
public interface IAppLifetime
{
    /// <summary>Restarts the app with an open window. Returns only if that failed, with the reason.</summary>
    string Restart();
}
