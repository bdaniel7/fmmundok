namespace RobertsRadio.Core.FsApi;

public class FsApiException : Exception
{
    public string? Status { get; }
    public string? Node { get; }

    public FsApiException(string message, string? status = null, string? node = null, Exception? inner = null)
        : base(message, inner)
    {
        Status = status;
        Node = node;
    }
}

public sealed class FsApiSessionException : FsApiException
{
    public FsApiSessionException(string message, string? status = null, string? node = null, Exception? inner = null)
        : base(message, status, node, inner) { }
}

public sealed class FsApiNodeException : FsApiException
{
    public FsApiNodeException(string message, string? status = null, string? node = null, Exception? inner = null)
        : base(message, status, node, inner) { }
}
