namespace DesktopIsland.Extensions;

public static class ExtensionRegistry
{
    public static List<IExtension> GetAll()
    {
        return
        [
#if DEBUG
            new Playground.Extension(),
#endif
            new Music.Extension(),
            new Docker.Extension(),
            new Calendar.Extension(),
        ];
    }
}