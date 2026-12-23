namespace MeitouDirectControl;

enum Press { Nothing, Tap, Hold }

/// <summary>Un tasto con due usi: il tocco vale al rilascio, tenuto vale appena passa il tempo e il rilascio dopo non fa niente.</summary>
sealed class TapHold
{
    public const float HoldSeconds = 0.4f;

    bool _wasDown = true, _armed;
    float _held;

    public Press Update(bool down, float dt)
    {
        bool fell = down && !_wasDown, rose = !down && _wasDown;
        _wasDown = down;
        if (fell) (_armed, _held) = (true, 0);
        else if (down) _held += dt;
        if (!_armed) return Press.Nothing;
        if (down && _held < HoldSeconds) return Press.Nothing;
        _armed = false;
        return rose ? Press.Tap : Press.Hold;
    }

    /// <summary>Quello che e' premuto adesso non conta piu'.</summary>
    public void Cancel() => (_wasDown, _armed) = (true, false);
}
