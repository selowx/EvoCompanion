namespace EvoCompanion.Core.Actions;

public interface IActionSink
{
    long Pulse(string id, int? ms = null);
    long Hold(string id);
    long Release(string id);
    long SetAxis(string id, float v);
    void ReleaseAll();
}
