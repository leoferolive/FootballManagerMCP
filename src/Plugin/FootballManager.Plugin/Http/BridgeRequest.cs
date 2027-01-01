using System.Collections.Specialized;
using System.Net;

namespace FootballManager.Plugin.Http;

// One request to the bridge, read whole. The bridge takes everything from the query: a body is read and dropped.
internal sealed record BridgeRequest(
    string Method, string Path, NameValueCollection Query, NameValueCollection Headers, IPEndPoint? Remote);
