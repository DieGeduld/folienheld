using Folienheld.Pruefung;
using UIKit;

UIApplication.Main(args, null, typeof(AppDelegate));

[Register("AppDelegate")]
sealed class AppDelegate : UIApplicationDelegate
{
    public override bool FinishedLaunching(UIApplication app, NSDictionary? options)
    {
        if (NSProcessInfo.ProcessInfo.Arguments is [_, "handy", .. var how]) _ = new Counterpart(how);
        else _ = Task.Run(async () => Environment.Exit(await Checks.Run(Console.WriteLine, []) == 0 ? 0 : 1));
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
        var text = new UILabel { Text = "Folienheld-Test\nBitte offen lassen.", Lines = 0, TextAlignment = UITextAlignment.Center, TextColor = UIColor.Label, Font = UIFont.PreferredTitle2! };
        Window = new((UIWindowScene)scene) { RootViewController = new() { View = text } };
        text.BackgroundColor = UIColor.SystemBackground;
        Window.MakeKeyAndVisible();
    }
}
