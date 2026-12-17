namespace Corathing.Contracts.Services;

/// <summary>
/// 옵션의 비밀 값(<see cref="Attributes.CoraSecretAttribute"/>)을 상태 파일에 쓸 때 감싸고, 읽을 때 푼다.
/// 감싼 값은 <c>corasecret:</c> 로 시작한다.
/// </summary>
public interface ISecretService
{
    /// <summary>
    /// 평문 → 상태 파일에 쓸 글자. 이미 감싼 값은 그대로 돌려준다.
    /// </summary>
    string Protect(string value);

    /// <summary>
    /// 상태 파일의 글자 → 평문. 감싸지 않은 값(예전 상태 파일의 평문)은 그대로 돌려준다.
    /// 풀 수 없으면(다른 PC·다른 Windows 사용자에서 만든 값, 손상) null.
    /// </summary>
    string? Unprotect(string value);
}
