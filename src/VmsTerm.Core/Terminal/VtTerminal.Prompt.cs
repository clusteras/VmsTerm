namespace VmsTerm.Core.Terminal;

/// <summary>
/// Manche Anwendungen verlassen ihre Maske, ohne invers oder fett wieder auszuschalten; der DCL-Prompt erscheint
/// dann in dieser Darstellung. Ein echtes VT420 zeigt das genauso. Hier wird der Prompt am Datenstrom erkannt:
/// Wagenrücklauf oder Zeilenvorschub, danach ohne jede Steuersequenz ein Wort mit "&gt;" oder "$" am Ende, und
/// dann kommt vorerst nichts mehr. Masken positionieren dagegen mit Steuersequenzen und bleiben unberührt.
/// </summary>
public sealed partial class VtTerminal
{
    /// <summary>Übrig gebliebene Zeichenattribute zurücksetzen, sobald ein Prompt erscheint.</summary>
    public bool ResetAttributesAtPrompt { get; set; } = true;

    private const int MaxPromptLength = 40; // SET PROMPT erlaubt 32 Zeichen

    /// <summary>Zeichen seit Beginn der Zeile, -1 = die Zeile kommt nicht als Prompt in Frage.</summary>
    private int _promptLength = -1;

    private void TrackPromptControl(byte b)
    {
        if (b is 0x0A or 0x0D) _promptLength = CursorCol == 0 ? 0 : -1;
        else if (b is not (0x00 or 0x07)) _promptLength = -1;
    }

    private void TrackPromptChar()
    {
        if (_promptLength >= 0 && ++_promptLength > MaxPromptLength) _promptLength = -1;
    }

    private void ResetAttributesIfPrompt()
    {
        if (!ResetAttributesAtPrompt || _attr == CellAttr.Default) return;
        if (_promptLength <= 0 || CursorCol != _promptLength) return;

        var cells = _lines[CursorRow].Cells;
        int end = _promptLength;
        while (end > 0 && cells[end - 1].Ch == ' ') end--;
        if (end == 0 || cells[end - 1].Ch is not ('>' or '$')) return;
        for (int i = 0; i < end; i++)
            if (cells[i].Ch == ' ') return;

        for (int i = 0; i < _promptLength; i++) cells[i].Attr = CellAttr.Default;
        _attr = CellAttr.Default;
    }
}
