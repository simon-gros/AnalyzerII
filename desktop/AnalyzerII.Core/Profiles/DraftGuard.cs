namespace AnalyzerII.Core.Profiles;

public enum DraftChoice { Save, Discard, Cancel }

/// P04.03: decides whether an editor may replace its calibration draft (profile switch, import,
/// new local profile, catalog reload, close). A clean draft is replaced without asking. Cancel, a
/// dismissed prompt or a failed save keep the current selection and edits.
public static class DraftGuard
{
    /// <param name="ask">Shown only for a dirty draft.</param>
    /// <param name="save">Saves the draft; returns true only if it is no longer dirty.</param>
    public static bool MayReplace(bool dirty, Func<DraftChoice> ask, Func<bool> save)
    {
        if (!dirty) return true;
        return ask() switch
        {
            DraftChoice.Discard => true,
            DraftChoice.Save => save(),
            _ => false,
        };
    }
}
