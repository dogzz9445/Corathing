using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

using Corathing.Contracts.Services;

namespace Corathing.Contracts.Configurations;

public class AppPreferenceState
{
    public bool UseSystemTheme { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ApplicationTheme? Theme { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ApplicationLanguage? Language { get; set; } = ApplicationLanguage.en_US;

    /// <summary>
    /// 다음 실행 때 템플릿 갤러리를 먼저 띄울지. 처음 실행(기본 상태 파일·새로 만든 상태)에만 true 이고, 갤러리를 한 번 열면 false 가 된다.
    /// 예전 상태 파일에는 없으므로(null) 기존 사용자에게는 뜨지 않는다.
    /// </summary>
    public bool? ShowTemplateGallery { get; set; }
}
