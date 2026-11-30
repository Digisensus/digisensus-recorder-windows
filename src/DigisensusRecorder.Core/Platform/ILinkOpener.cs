namespace DigisensusRecorder.Core;

public interface ILinkOpener
{
    void Open(string link);

    void OpenFile(string path);
}
