namespace Corathing.Widgets.Basics.DataSources.NetworkProfiles;

public class NetworkProfilesDataSourceOption
{
    /// <summary>
    /// 프로파일에 어댑터가 없을 때 쓸 어댑터 이름. 비우면 게이트웨이가 있는 켜진 어댑터.
    /// </summary>
    public string? DefaultAdapter { get; set; }

    /// <summary>
    /// 프로파일 목록. 리스트 위젯·설정 화면에서 add/update/remove/duplicate/capture 액션으로 바뀌고 여기에 저장된다.
    /// </summary>
    public List<NetworkProfile> Profiles { get; set; } = new();
}
