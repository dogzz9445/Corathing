namespace Corathing.Widgets.Basics.DataSources.Links;

/// <summary>
/// 열린 연결 하나 (TCP 스트림, UDP 소켓, 시리얼 포트).
/// </summary>
public interface ILinkConnection : IDisposable
{
    Task SendAsync(byte[] bytes, CancellationToken cancellationToken);

    /// <summary>
    /// 받은 바이트. 상대가 닫으면 null. <see cref="IDisposable.Dispose"/> 하면 예외로 끝난다.
    /// </summary>
    Task<byte[]?> ReceiveAsync();
}
