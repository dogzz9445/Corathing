using System.Windows.Controls;

using Corathing.Contracts.Services;
using Corathing.Organizer.WPF.ViewModels;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Organizer.WPF.Views;

/// <summary>템플릿 갤러리. 매개변수로 true 를 주면 처음 실행 안내와 "지금 구성 유지" 버튼이 나온다.</summary>
public partial class TemplateGalleryView : Page, INavigationView
{
    public TemplateGalleryViewModel ViewModel { get; }

    public TemplateGalleryView()
    {
        InitializeComponent();

        DataContext = ViewModel = App.Current.Services.GetRequiredService<TemplateGalleryViewModel>();
    }

    public void OnPreviewGoback(object? parameter = null)
    {
    }

    public void OnBack(object? parameter = null)
    {
    }

    public void OnForward(object? parameter = null)
    {
        ViewModel.IsFirstRun = parameter is true;
    }
}
