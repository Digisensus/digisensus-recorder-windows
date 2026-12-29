using System.Net;
using System.Text;

namespace DigisensusRecorder.Core;

internal sealed class MultipartUpload : HttpContent
{
    private readonly byte[] head;
    private readonly byte[] tail;
    private readonly string file;
    private readonly long fileLength;

    public MultipartUpload(IEnumerable<KeyValuePair<string, string>> fields, string fileField, string fileName, string contentType, string file)
    {
        var boundary = $"digisensus-recorder-{Guid.NewGuid().ToString().ToUpperInvariant()}";
        var text = new StringBuilder();
        foreach (var (name, value) in fields)
        {
            text.Append($"--{boundary}\r\nContent-Disposition: form-data; name=\"{Quoted(name)}\"\r\n\r\n{value}\r\n");
        }
        text.Append($"--{boundary}\r\nContent-Disposition: form-data; name=\"{Quoted(fileField)}\"; filename=\"{Quoted(fileName)}\"\r\n");
        text.Append($"Content-Type: {contentType}\r\n\r\n");
        head = Encoding.UTF8.GetBytes(text.ToString());
        tail = Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n");
        this.file = file;
        fileLength = new FileInfo(file).Length;
        Headers.TryAddWithoutValidation("Content-Type", $"multipart/form-data; boundary={boundary}");
    }

    private static string Quoted(string name) => name.Replace("\"", "%22").Replace("\r", "%0D").Replace("\n", "%0A");

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        await stream.WriteAsync(head).ConfigureAwait(false);
        await using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true))
        {
            await input.CopyToAsync(stream, 1 << 20).ConfigureAwait(false);
        }
        await stream.WriteAsync(tail).ConfigureAwait(false);
    }

    protected override bool TryComputeLength(out long length)
    {
        length = head.Length + fileLength + tail.Length;
        return true;
    }
}
