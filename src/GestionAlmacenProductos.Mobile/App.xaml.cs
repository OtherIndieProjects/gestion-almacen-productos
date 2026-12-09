using GestionAlmacenProductos.Mobile.Pages;
using GestionAlmacenProductos.Mobile.Services;

namespace GestionAlmacenProductos.Mobile;

public partial class App : Application
{
    public App(LoginPage loginPage)
    {
        InitializeComponent();
        MainPage = new NavigationPage(loginPage);
    }
}
