namespace DesktopIsland.Extensions;

public static class ExtensionRegistry
{
    public static List<IExtension> GetAll()
    {
        return
        [
            new Music.Extension(),
            new Calendar.Extension(),
            new Docker.Extension(),
        ];
    }
}