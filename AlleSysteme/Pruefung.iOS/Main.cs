using Folienheld.Pruefung;
using UIKit;

UIApplication.Main(args, null, typeof(AppDelegate));

[Register("AppDelegate")]
sealed class AppDelegate : UIApplicationDelegate
{
    public override bool FinishedLaunching(UIApplication app, NSDictionary? options)
    {
        _ = Task.Run(async () => Environment.Exit(await Checks.Run(Console.WriteLine, []) == 0 ? 0 : 1));
        return true;
    }

    // Ab iOS 27 stürzt eine App ohne Szene beim Start ab.
    public override UISceneConfiguration GetConfiguration(UIApplication app, UISceneSession session, UISceneConnectionOptions options) =>
        new("Standard", session.Role) { DelegateType = typeof(SceneDelegate) };
}

[Register("SceneDelegate")]
sealed class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    [Export("window")] public UIWindow? Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions options)
    {
        Window = new((UIWindowScene)scene) { RootViewController = new() };
        Window.MakeKeyAndVisible();
    }
}
