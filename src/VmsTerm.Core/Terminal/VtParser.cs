using System.Text;

namespace VmsTerm.Core.Terminal;

/// <summary>Empfänger der vom Parser erkannten Aktionen.</summary>
public interface IVtHandler
{
    void Print(byte b);
    void Execute(byte b);
    void EscDispatch(string intermediates, byte final);
    void CsiDispatch(char privateMarker, IReadOnlyList<int> parameters, string intermediates, byte final);
    void DcsDispatch(char privateMarker, IReadOnlyList<int> parameters, string intermediates, byte final, string data);
}

/// <summary>
/// Byte-orientierter Zustandsautomat nach dem DEC-ANSI-Parser-Modell (vt100.net).
/// Verarbeitet 7-Bit- und 8-Bit-Steuerzeichen (C1). Bytes 0xA0..0xFF sind druckbar (DEC MCS).
/// </summary>
public sealed class VtParser
{
    private enum State
    {
        Ground, Escape, EscapeIntermediate,
        CsiEntry, CsiParam, CsiIntermediate, CsiIgnore,
        DcsEntry, DcsParam, DcsIntermediate, DcsPassthrough, DcsIgnore,
        OscString, SosPmApcString,
    }

    private const int MaxParams = 32;
    private const int MaxDcs = 4096;

    private readonly IVtHandler _h;
    private State _state = State.Ground;
    private readonly StringBuilder _intermediates = new();
    private readonly List<int> _params = new();
    private int _current = -1;          // aktueller Parameter, -1 = nicht angegeben
    private char _private;
    private bool _ignoreParams;
    private readonly StringBuilder _dcs = new();
    private byte _dcsFinal;
    private bool _escInString;          // ESC innerhalb DCS/OSC (für ST = ESC \)

    public VtParser(IVtHandler handler) => _h = handler;

    public void Feed(ReadOnlySpan<byte> data)
    {
        foreach (var b in data) Step(b);
    }

    private void Step(byte b)
    {
        // Zeichenketten (DCS/OSC/SOS/PM/APC) werden mit ST (ESC \ oder 0x9C) beendet.
        if (_state is State.DcsPassthrough or State.DcsIgnore or State.OscString or State.SosPmApcString)
        {
            if (_escInString)
            {
                _escInString = false;
                if (b == (byte)'\\') { EndString(); return; }
                // anderes ESC: String abbrechen und ESC normal verarbeiten
                EndString(dispatch: false);
                EnterEscape();
                Step(b);
                return;
            }
            if (b == 0x1B) { _escInString = true; return; }
            if (b == 0x9C || b == 0x07 && _state == State.OscString) { EndString(); return; }
            if (b == 0x18 || b == 0x1A) { EndString(dispatch: false); _state = State.Ground; return; }
            if (_state == State.DcsPassthrough && _dcs.Length < MaxDcs) _dcs.Append((char)b);
            return;
        }

        // "Anywhere"-Übergänge
        switch (b)
        {
            case 0x18: // CAN
            case 0x1A: // SUB
                _state = State.Ground;
                if (b == 0x1A) _h.Print((byte)'?');
                return;
            case 0x1B:
                EnterEscape();
                return;
            case 0x90: EnterDcs(); return;
            case 0x9B: EnterCsi(); return;
            case 0x9D: _state = State.OscString; return;
            case 0x98: case 0x9E: case 0x9F: _state = State.SosPmApcString; return;
            case 0x9C: _state = State.Ground; return;
        }
        if (b >= 0x80 && b <= 0x9F)
        {
            _state = State.Ground;
            _h.Execute(b);
            return;
        }

        switch (_state)
        {
            case State.Ground:
                if (b < 0x20) _h.Execute(b);
                else if (b != 0x7F) _h.Print(b);
                break;

            case State.Escape:
                if (b < 0x20) _h.Execute(b);
                else if (b <= 0x2F) { _intermediates.Append((char)b); _state = State.EscapeIntermediate; }
                else if (b == (byte)'[') EnterCsi();
                else if (b == (byte)']') _state = State.OscString;
                else if (b == (byte)'P') EnterDcs();
                else if (b is (byte)'X' or (byte)'^' or (byte)'_') _state = State.SosPmApcString;
                else if (b <= 0x7E) { _h.EscDispatch(_intermediates.ToString(), b); _state = State.Ground; }
                break;

            case State.EscapeIntermediate:
                if (b < 0x20) _h.Execute(b);
                else if (b <= 0x2F) _intermediates.Append((char)b);
                else if (b <= 0x7E) { _h.EscDispatch(_intermediates.ToString(), b); _state = State.Ground; }
                break;

            case State.CsiEntry:
            case State.CsiParam:
            case State.CsiIntermediate:
            case State.CsiIgnore:
                StepCsi(b);
                break;

            case State.DcsEntry:
            case State.DcsParam:
            case State.DcsIntermediate:
                StepDcsHeader(b);
                break;
        }
    }

    private void StepCsi(byte b)
    {
        if (b < 0x20) { _h.Execute(b); return; }
        if (b == 0x7F) return;

        if (_state == State.CsiIgnore)
        {
            if (b >= 0x40 && b <= 0x7E) _state = State.Ground;
            return;
        }

        if (b >= 0x30 && b <= 0x3F)
        {
            if (_state == State.CsiIntermediate) { _state = State.CsiIgnore; return; }
            if (b >= 0x3C) // privater Marker < = > ?
            {
                if (_state == State.CsiEntry) { _private = (char)b; _state = State.CsiParam; }
                else _state = State.CsiIgnore;
                return;
            }
            _state = State.CsiParam;
            AddParamByte(b);
            return;
        }
        if (b >= 0x20 && b <= 0x2F)
        {
            _intermediates.Append((char)b);
            _state = State.CsiIntermediate;
            return;
        }
        // Final 0x40..0x7E
        FinishParam();
        _h.CsiDispatch(_private, _params, _intermediates.ToString(), b);
        _state = State.Ground;
    }

    private void StepDcsHeader(byte b)
    {
        if (b < 0x20 || b == 0x7F) return;
        if (b >= 0x30 && b <= 0x3F)
        {
            if (_state == State.DcsIntermediate) { _state = State.DcsIgnore; return; }
            if (b >= 0x3C)
            {
                if (_state == State.DcsEntry) { _private = (char)b; _state = State.DcsParam; }
                else _state = State.DcsIgnore;
                return;
            }
            _state = State.DcsParam;
            AddParamByte(b);
            return;
        }
        if (b >= 0x20 && b <= 0x2F)
        {
            _intermediates.Append((char)b);
            _state = State.DcsIntermediate;
            return;
        }
        FinishParam();
        _dcsFinal = b;
        _dcs.Clear();
        _state = State.DcsPassthrough;
    }

    private void AddParamByte(byte b)
    {
        if (_ignoreParams) return;
        if (b == (byte)';')
        {
            FinishParam();
            return;
        }
        if (b == (byte)':') return; // Sub-Parameter werden ignoriert
        int d = b - '0';
        if (d < 0 || d > 9) return;
        _current = _current < 0 ? d : Math.Min(_current * 10 + d, 99999);
    }

    private void FinishParam()
    {
        if (_params.Count < MaxParams) _params.Add(_current);
        else _ignoreParams = true;
        _current = -1;
    }

    private void EndString(bool dispatch = true)
    {
        if (dispatch && _state == State.DcsPassthrough)
            _h.DcsDispatch(_private, _params, _intermediates.ToString(), _dcsFinal, _dcs.ToString());
        _escInString = false;
        _state = State.Ground;
    }

    private void Clear()
    {
        _intermediates.Clear();
        _params.Clear();
        _current = -1;
        _private = '\0';
        _ignoreParams = false;
    }

    private void EnterEscape() { Clear(); _state = State.Escape; }
    private void EnterCsi() { Clear(); _state = State.CsiEntry; }
    private void EnterDcs() { Clear(); _state = State.DcsEntry; }
}
