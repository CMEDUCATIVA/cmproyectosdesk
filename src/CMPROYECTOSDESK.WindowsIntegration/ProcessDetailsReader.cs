using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Lee de un proceso vivo su ejecutable, su línea de órdenes y su carpeta de trabajo.
///
/// La ruta del ejecutable la da Windows sin más. Lo otro no: la línea de órdenes de un
/// proceso ajeno solo vive en su propia memoria, en el bloque de entorno, y hay que ir a
/// buscarla allí. Son tres saltos —bloque de entorno, parámetros, cadena— y cada uno es una
/// lectura de la memoria del otro proceso.
///
/// Ese camino usa API interna de Windows, así que **fallar es una posibilidad normal**, no
/// un error: procesos protegidos, procesos elevados, procesos de 32 bits vistos desde uno de
/// 64, y procesos que se cierran justo mientras se les pregunta. En todos esos casos se
/// devuelve lo que se haya podido leer y el resto vacío. Nunca se lanza hacia arriba: quien
/// llama está guardando datos de fondo y no debe romperse porque un programa no se deje
/// mirar.
/// </summary>
public sealed class ProcessDetailsReader : IProcessDetailsReader
{
    private readonly ILogger<ProcessDetailsReader> _logger;

    public ProcessDetailsReader(ILogger<ProcessDetailsReader> logger) => _logger = logger;

    public ProcessDetails? Read(int processId)
    {
        if (processId <= 0)
        {
            return null;
        }

        // Se piden los dos permisos juntos: consultar y leer memoria. Ninguno de los dos
        // exige elevación para procesos del mismo usuario, que es el caso normal.
        var process = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_VM_READ,
            false,
            (uint)processId);

        if (process == 0)
        {
            _logger.LogDebug("El proceso {Pid} no se dejó abrir para leer sus datos.", processId);
            return null;
        }

        try
        {
            var executable = ReadExecutablePath(process);
            var (commandLine, workingDirectory) = ReadParameters(process, processId);

            return executable is null && commandLine is null && workingDirectory is null
                ? null
                : new ProcessDetails(executable, commandLine, workingDirectory);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudieron leer los datos del proceso {Pid}.", processId);
            return null;
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    private static string? ReadExecutablePath(nint process)
    {
        var size = (uint)1024;
        var buffer = new StringBuilder((int)size);

        return NativeMethods.QueryFullProcessImageNameW(process, 0, buffer, ref size)
            ? buffer.ToString()
            : null;
    }

    /// <summary>
    /// Los dos datos que hay que ir a buscar a la memoria del proceso. Van juntos porque
    /// comparten todo el camino: el mismo bloque de entorno y la misma estructura de
    /// parámetros, leídos una sola vez.
    /// </summary>
    private (string? CommandLine, string? WorkingDirectory) ReadParameters(nint process, int processId)
    {
        var status = NativeMethods.NtQueryInformationProcess(
            process, 0, out var info, Marshal.SizeOf<NativeMethods.ProcessBasicInformation>(), out _);

        if (status != 0 || info.PebBaseAddress == 0)
        {
            _logger.LogDebug(
                "El proceso {Pid} no dio su bloque de entorno (estado {Status:X8}).", processId, status);
            return (null, null);
        }

        // Primer salto: dentro del bloque de entorno, el puntero a los parámetros.
        var parameters = ReadPointer(process, info.PebBaseAddress + NativeMethods.PebProcessParametersOffset);

        if (parameters == 0)
        {
            return (null, null);
        }

        // Segundo y tercer salto: cada cadena se describe con longitud y puntero, y el texto
        // está en otro sitio.
        var commandLine = ReadUnicodeString(
            process, parameters + NativeMethods.ParametersCommandLineOffset);

        var workingDirectory = ReadUnicodeString(
            process, parameters + NativeMethods.ParametersCurrentDirectoryOffset);

        return (commandLine, workingDirectory);
    }

    private static nint ReadPointer(nint process, nint address)
    {
        var buffer = Marshal.AllocHGlobal(nint.Size);

        try
        {
            return NativeMethods.ReadProcessMemory(process, address, buffer, nint.Size, out var read)
                   && read == nint.Size
                ? Marshal.ReadIntPtr(buffer)
                : 0;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// Una cadena nativa de Windows: primero se lee su descripción —cuánto mide y dónde
    /// está— y después el texto. No acaba en cero, así que la longitud es la única forma de
    /// saber dónde termina.
    /// </summary>
    private static string? ReadUnicodeString(nint process, nint address)
    {
        var header = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.UnicodeString>());

        try
        {
            if (!NativeMethods.ReadProcessMemory(
                    process, address, header, Marshal.SizeOf<NativeMethods.UnicodeString>(), out _))
            {
                return null;
            }

            var descriptor = Marshal.PtrToStructure<NativeMethods.UnicodeString>(header);

            // Una cadena vacía no es un fallo. Un tamaño desproporcionado sí: significa que
            // se está leyendo basura, y más vale quedarse sin el dato que devolver ruido.
            if (descriptor.Buffer == 0 || descriptor.Length == 0 || descriptor.Length > 32768)
            {
                return null;
            }

            var text = Marshal.AllocHGlobal(descriptor.Length);

            try
            {
                if (!NativeMethods.ReadProcessMemory(
                        process, descriptor.Buffer, text, descriptor.Length, out var read)
                    || read == 0)
                {
                    return null;
                }

                return Marshal.PtrToStringUni(text, (int)read / 2)?.TrimEnd('\0');
            }
            finally
            {
                Marshal.FreeHGlobal(text);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(header);
        }
    }
}
