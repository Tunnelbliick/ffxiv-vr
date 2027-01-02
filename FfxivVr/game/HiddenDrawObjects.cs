using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using System.Collections.Generic;

namespace FfxivVR;

public unsafe class HiddenDrawObjects
{
    private const byte VisibleFlag = 1;

    private readonly HashSet<nint> hidden = new();

    public void Hide(DrawObject* drawObject)
    {
        if (drawObject == null || (drawObject->Flags & VisibleFlag) == 0)
        {
            return;
        }
        drawObject->Flags = (byte)(drawObject->Flags & ~VisibleFlag);
        hidden.Add((nint)drawObject);
    }

    public void Show(DrawObject* drawObject, bool hiddenByGame)
    {
        if (drawObject == null || !hidden.Remove((nint)drawObject) || hiddenByGame)
        {
            return;
        }
        drawObject->Flags |= VisibleFlag;
    }

    public void Forget()
    {
        hidden.Clear();
    }
}