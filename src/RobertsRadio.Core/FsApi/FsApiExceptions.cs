using System.Net;

namespace RobertsRadio.Core.FsApi;

public class FsApiException : Exception
{
    public string? Status { get; }
    public string? Node { get; }
    public HttpStatusCode? HttpStatus { get; }

    public FsApiException(string message, string? status = null, string? node = null, Exception? inner = null, HttpStatusCode? httpStatus = null)
        : base(message, inner)
    {
        Status = status;
        Node = node;
        HttpStatus = httpStatus;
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
