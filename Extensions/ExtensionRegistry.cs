namespace DesktopIsland.Extensions;

public static class ExtensionRegistry
{
    public static List<IExtension> GetAll()
    {
        return
        [
            new Music.Extension(),
            new Docker.Extension(),
            //new Music.Extension(),
            new Calendar.Extension(),
        ];
    }
}