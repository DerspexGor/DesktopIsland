namespace DesktopIsland.Extensions;

public static class ExtensionRegistry
{
    public static List<IExtension> GetAll()
    {
        return
        [
        #if DEBUG
            new Playground.Extension(),
            new Calendar.Extension(),
        #endif
            new Music.Extension(),
            new Docker.Extension(),
        ];
    }
}
