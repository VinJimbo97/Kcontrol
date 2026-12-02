namespace KControl.Core.IO;

/// <summary>Escritura de archivos que nunca deja uno a medio escribir.</summary>
public static class AtomicFile
{
    /// <summary>
    /// Escribe un archivo temporal al lado y luego lo mueve encima del original. Mover dentro de la misma
    /// carpeta es una sola operación del sistema de archivos, así que si la app se cierra o se va la luz a
    /// mitad, queda el archivo viejo o el nuevo, nunca uno a medias.
    /// </summary>
    public static void WriteAllText(string path, string contents)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        var temp = fullPath + ".tmp";
        try
        {
            File.WriteAllText(temp, contents);
            File.Move(temp, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
