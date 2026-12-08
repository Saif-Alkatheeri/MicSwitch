namespace MicSwitch.Services;

public enum OverlayAction { Nothing, Hide, ShowBrief, ShowAndStay }

/// <summary>Decides what the overlay should do. Kept separate so it is easy to test.</summary>
public static class OverlayLogic
{
    /// <param name="userAction">True when you pressed the shortcut / button, false for other changes.</param>
    public static OverlayAction Decide(OverlayMode mode, bool muted, bool userAction) => mode switch
    {
        OverlayMode.Off => OverlayAction.Hide,
        OverlayMode.Brief => userAction ? OverlayAction.ShowBrief : OverlayAction.Nothing,
        OverlayMode.Always => OverlayAction.ShowAndStay,
        OverlayMode.WhileMuted => muted
            ? OverlayAction.ShowAndStay
            : (userAction ? OverlayAction.ShowBrief : OverlayAction.Hide),
        _ => OverlayAction.Nothing,
    };
}
