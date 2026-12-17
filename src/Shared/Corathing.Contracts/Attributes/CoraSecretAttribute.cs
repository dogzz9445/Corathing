namespace Corathing.Contracts.Attributes;

/// <summary>
/// 위젯·데이터소스 옵션의 비밀 값(토큰, 비밀번호). 붙일 수 있는 속성 타입은 <c>string</c> 과
/// <c>Dictionary&lt;string, string&gt;</c>(값만 비밀, 예: HTTP 헤더).
/// <list type="bullet">
/// <item>상태 파일에는 <see cref="Services.ISecretService"/> 로 암호화해서 쓰고, 위젯·데이터소스를 만들 때 푼다.</item>
/// <item>레이아웃 매니페스트로 내보낼 때 빠진다. 매니페스트에 직접 적어 가져오는 것은 된다.</item>
/// <item>가져오기(Merge)로 같은 id 의 데이터소스를 바꿀 때 매니페스트에 이 값이 없으면 기존 값을 이어 쓴다.</item>
/// </list>
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class CoraSecretAttribute : Attribute
{
}
