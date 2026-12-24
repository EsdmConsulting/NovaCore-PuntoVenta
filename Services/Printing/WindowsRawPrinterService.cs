using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Services.Configuration;

namespace NovaCoreESDM.Services.Printing;

public class WindowsRawPrinterService
{
    // =========================================================
    // CONFIGURACIÓN
    // =========================================================

    // La impresora YA NO está fija en el código.
    // Se lee de printer-config.json (pantalla Configuración > Impresora).
    private readonly PrinterConfigurationService
        _configuracionImpresora = new();

    private string ObtenerNombreImpresoraConfigurada()
    {
        var nombre =
            _configuracionImpresora.ObtenerNombreImpresora();

        if (string.IsNullOrWhiteSpace(nombre))
            throw new ImpresoraNoConfiguradaException();

        return nombre;
    }


    // =========================================================
    // ESTRUCTURA DOCUMENTO WINDOWS
    // =========================================================

    [StructLayout(
        LayoutKind.Sequential,
        CharSet = CharSet.Unicode)]
    private class DOC_INFO_1
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pDocName =
            string.Empty;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pOutputFile;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string pDataType =
            "RAW";
    }


    // =========================================================
    // WINDOWS PRINT SPOOLER
    // =========================================================

    [DllImport(
        "winspool.drv",
        EntryPoint = "OpenPrinterW",
        SetLastError = true,
        CharSet = CharSet.Unicode)]
    private static extern bool OpenPrinter(
        string pPrinterName,
        out IntPtr phPrinter,
        IntPtr pDefault);


    [DllImport(
        "winspool.drv",
        SetLastError = true)]
    private static extern bool ClosePrinter(
        IntPtr hPrinter);


    [DllImport(
        "winspool.drv",
        EntryPoint = "StartDocPrinterW",
        SetLastError = true,
        CharSet = CharSet.Unicode)]
    private static extern int StartDocPrinter(
        IntPtr hPrinter,
        int level,
        [In] DOC_INFO_1 docInfo);


    [DllImport(
        "winspool.drv",
        SetLastError = true)]
    private static extern bool EndDocPrinter(
        IntPtr hPrinter);


    [DllImport(
        "winspool.drv",
        SetLastError = true)]
    private static extern bool StartPagePrinter(
        IntPtr hPrinter);


    [DllImport(
        "winspool.drv",
        SetLastError = true)]
    private static extern bool EndPagePrinter(
        IntPtr hPrinter);


    [DllImport(
        "winspool.drv",
        SetLastError = true)]
    private static extern bool WritePrinter(
        IntPtr hPrinter,
        IntPtr pBytes,
        int dwCount,
        out int dwWritten);
    
    
    
    


    // =========================================================
    // IMPRESIÓN GENÉRICA
    // =========================================================

    /*
     * Este método será utilizado por TicketVentaService.
     *
     * Recibe directamente los bytes ESC/POS
     * que queremos mandar a la impresora.
     */
    public Task<bool> ImprimirAsync(
        byte[] contenido,
        string nombreDocumento = "Punto de Venta - Ticket")
    {
        string nombreImpresora;

        try
        {
            nombreImpresora = ObtenerNombreImpresoraConfigurada();
        }
        catch (Exception ex)
        {
            // Igual que antes: el error (sin impresora) llega al hacer await.
            return Task.FromException<bool>(ex);
        }

        // Un trabajo anterior no respondió a tiempo y sigue vivo (tiene el
        // candado): no se hace esperar 15 s a cada impresión para luego
        // descartarla; se rechaza de inmediato hasta que Windows lo suelte.
        if (ImpresoraAtorada)
        {
            Console.WriteLine($"IMPRESIÓN RECHAZADA: la impresora sigue atorada con un trabajo anterior que no respondió ({nombreDocumento}).");
            NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar($"impresora atorada, se rechazó «{nombreDocumento}»");
            return Task.FromResult(false);
        }

        var seguimiento = Seguimiento.Value;

        var trabajo = Task.Run(
            () =>
            {
                // Un trabajo a la vez: la impresión automática de pases en
                // caja puede coincidir con el ticket de una venta. Si otro
                // trabajo se quedó atorado (impresora apagada, cola de Windows
                // detenida…), no se espera para siempre detrás de él.
                if (!Monitor.TryEnter(CandadoImpresion, EsperaTurnoImpresion))
                {
                    Console.WriteLine($"IMPRESIÓN DESCARTADA: la impresora sigue ocupada con un trabajo anterior ({nombreDocumento}).");
                    return false;
                }

                try
                {
                    return ImprimirRaw(nombreImpresora,
                        contenido,
                        nombreDocumento
                    );
                }
                finally
                {
                    Monitor.Exit(CandadoImpresion);
                }
            }
        );

        return EsperarConLimiteAsync(trabajo, nombreDocumento, atorarSiExcede: true, seguimiento);
    }


    // =========================================================
    // TRABAJO ATORADO
    // =========================================================
    //
    // Si un trabajo excede LimiteImpresion se da por no impreso, pero el
    // hilo sigue dentro de OpenPrinter/WritePrinter con el candado. Se
    // guarda aquí hasta que termine: mientras siga vivo, la impresora se
    // considera atorada y las impresiones nuevas fallan al instante.
    // =========================================================

    private static Task<bool>? _trabajoAtorado;

    /// <summary>Hay un trabajo anterior que no respondió y sigue en curso.</summary>
    public static bool ImpresoraAtorada => Volatile.Read(ref _trabajoAtorado) is { IsCompleted: false };

    /// <summary>
    /// Permite a quien imprime saber si SU trabajo fue el que se atoró
    /// (para no reintentar algo que quizá todavía salga impreso).
    /// Se asigna antes de llamar a ImprimirAsync en el mismo flujo async.
    /// </summary>
    public sealed class SeguimientoImpresion
    {
        public Task<bool>? TrabajoAtorado { get; internal set; }
    }

    public static readonly AsyncLocal<SeguimientoImpresion?> Seguimiento = new();


    /// <summary>
    /// Windows a veces no regresa de OpenPrinter/WritePrinter (impresora USB
    /// desconectada, compartida en otra PC dormida…). El punto de venta no
    /// espera más de este tiempo: lo da por no impreso y sigue.
    /// </summary>
    private static readonly TimeSpan LimiteImpresion = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan EsperaTurnoImpresion = TimeSpan.FromSeconds(15);

    private static async Task<bool> EsperarConLimiteAsync(
        Task<bool> trabajo,
        string nombreDocumento,
        bool atorarSiExcede = false,
        SeguimientoImpresion? seguimiento = null)
    {
        try
        {
            return await trabajo.WaitAsync(LimiteImpresion);
        }
        catch (TimeoutException)
        {
            Console.WriteLine($"LA IMPRESORA NO RESPONDIÓ EN {LimiteImpresion.TotalSeconds:N0} s ({nombreDocumento}).");
            NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar($"la impresora no respondió ({nombreDocumento})");

            if (atorarSiExcede)
            {
                Volatile.Write(ref _trabajoAtorado, trabajo);

                if (seguimiento is not null)
                    seguimiento.TrabajoAtorado = trabajo;

                _ = trabajo.ContinueWith(t =>
                {
                    var resultado = t.Status == TaskStatus.RanToCompletion ? (t.Result ? "sí imprimió" : "no imprimió") : "falló";
                    Console.WriteLine($"El trabajo atorado terminó ({nombreDocumento}): {resultado}. La impresora queda libre.");
                    Interlocked.CompareExchange(ref _trabajoAtorado, null, trabajo);
                }, TaskScheduler.Default);
            }

            return false;
        }
    }

    private static readonly object CandadoImpresion = new();
    
    


    // =========================================================
    // IMPRESIÓN DE PRUEBA
    // =========================================================

    public Task<bool> ImprimirPruebaAsync()
    {
        return EsperarConLimiteAsync(Task.Run(
            () =>
            {
                var contenido = ConstruirPrueba( ObtenerNombreImpresoraConfigurada());

                return ImprimirRaw( ObtenerNombreImpresoraConfigurada(),
                    contenido,
                    "Punto de Venta - Prueba ESC/POS"
                );
            }), "prueba");
    }
    
    
    
    // =========================================================
    // ABRIR CAJÓN DE EFECTIVO
    // =========================================================

    public Task<bool> AbrirCajonAsync()
    {
        return EsperarConLimiteAsync(Task.Run(
            () =>
            {
                /*
                 * ESC/POS:
                 *
                 * ESC p m t1 t2
                 *
                 * 0x1B = ESC
                 * 0x70 = p
                 * 0x00 = pin / conector 0
                 * 0x19 = duración del pulso ON
                 * 0xFA = duración del pulso OFF
                 *
                 * IMPORTANTE:
                 * Este comando NO imprime.
                 *
                 * Únicamente le pide a la impresora
                 * que envíe el pulso eléctrico
                 * al puerto del cajón.
                 */

                /*
                 * Se manda a los DOS conectores del cajón (pin 2 = m 0 y
                 * pin 5 = m 1): hay cajones cableados a uno u otro. Al
                 * conector que no tiene cajón no le pasa nada.
                 */
                var comandoAbrirCajon =
                    new byte[]
                    {
                        0x1B, 0x70, 0x00, 0x19, 0xFA,
                        0x1B, 0x70, 0x01, 0x19, 0xFA
                    };


                return ImprimirRaw( ObtenerNombreImpresoraConfigurada(),
                    comandoAbrirCajon,
                    "Grupo Luis Fer - Abrir cajon"
                );
            }), "abrir cajón");
    }


    // =========================================================
    // CONSTRUIR TICKET DE PRUEBA
    // =========================================================

    private static byte[] ConstruirPrueba(string nombreImpresora)
    {
        var bytes =
            new List<byte>();


        // Inicializar ESC/POS
        bytes.AddRange(
            new byte[]
            {
                0x1B,
                0x40
            });
        

        // =====================================================
        // CENTRAR
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1B,
                0x61,
                0x01
            });


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "NOVA CORE\n"));


        // =====================================================
        // NEGRITAS ON
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1B,
                0x45,
                0x01
            });


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "PRUEBA DE IMPRESION\n"));


        // =====================================================
        // NEGRITAS OFF
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1B,
                0x45,
                0x00
            });


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                $"\n{nombreImpresora}\n"));


        


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "\n"));


        // =====================================================
        // ALINEAR IZQUIERDA
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1B,
                0x61,
                0x00
            });


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "------------------------------------------\n"));


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "Si puedes leer este ticket,\n"));


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "El Punto de Venta ya se comunica con la impresora.\n"));


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "------------------------------------------\n\n"));


        // =====================================================
        // CENTRAR NUEVAMENTE
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1B,
                0x61,
                0x01
            });


        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                "PRUEBA EXITOSA\n\n\n"));


        // =====================================================
        // CORTE PARCIAL
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1D,
                0x56,
                0x01
            });


        return bytes.ToArray();
    }


    // =========================================================
    // ENVIAR DATOS RAW A WINDOWS
    // =========================================================

    private static bool ImprimirRaw(
        string printerName,
        byte[] bytes,
        string nombreDocumento)
    {
        IntPtr hPrinter =
            IntPtr.Zero;

        IntPtr unmanagedBytes =
            IntPtr.Zero;

        var documentoIniciado =
            false;

        var paginaIniciada =
            false;


        try
        {
            // =================================================
            // ABRIR IMPRESORA
            // =================================================

            if (
                !OpenPrinter(
                    printerName,
                    out hPrinter,
                    IntPtr.Zero)
            )
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    $"No fue posible abrir la impresora '{printerName}'.");
            }


            // =================================================
            // INFORMACIÓN DEL DOCUMENTO
            // =================================================

            var docInfo =
                new DOC_INFO_1
                {
                    pDocName =
                        nombreDocumento,

                    pDataType =
                        "RAW"
                };


            // =================================================
            // INICIAR DOCUMENTO
            // =================================================

            var job =
                StartDocPrinter(
                    hPrinter,
                    1,
                    docInfo);


            if (job == 0)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "No fue posible iniciar el documento de impresión.");
            }


            documentoIniciado =
                true;


            // =================================================
            // INICIAR PÁGINA
            // =================================================

            if (!StartPagePrinter(hPrinter))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "No fue posible iniciar la página de impresión.");
            }


            paginaIniciada =
                true;


            // =================================================
            // COPIAR BYTES
            // =================================================

            unmanagedBytes =
                Marshal.AllocCoTaskMem(
                    bytes.Length);


            Marshal.Copy(
                bytes,
                0,
                unmanagedBytes,
                bytes.Length);


            // =================================================
            // ENVIAR A IMPRESORA
            // =================================================

            if (
                !WritePrinter(
                    hPrinter,
                    unmanagedBytes,
                    bytes.Length,
                    out var bytesWritten)
            )
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "No fue posible enviar datos a la impresora.");
            }


            return
                bytesWritten ==
                bytes.Length;
        }
        finally
        {
            // =================================================
            // CERRAR PÁGINA
            // =================================================

            if (
                paginaIniciada &&
                hPrinter != IntPtr.Zero
            )
            {
                EndPagePrinter(
                    hPrinter);
            }


            // =================================================
            // CERRAR DOCUMENTO
            // =================================================

            if (
                documentoIniciado &&
                hPrinter != IntPtr.Zero
            )
            {
                EndDocPrinter(
                    hPrinter);
            }


            // =================================================
            // LIBERAR MEMORIA
            // =================================================

            if (
                unmanagedBytes !=
                IntPtr.Zero
            )
            {
                Marshal.FreeCoTaskMem(
                    unmanagedBytes);
            }


            // =================================================
            // CERRAR IMPRESORA
            // =================================================

            if (
                hPrinter !=
                IntPtr.Zero
            )
            {
                ClosePrinter(
                    hPrinter);
            }
        }
    }
}


// =============================================================
// SE LANZA CUANDO NO HAY IMPRESORA FIJA EN ESTE EQUIPO
// =============================================================

public class ImpresoraNoConfiguradaException : Exception
{
    public ImpresoraNoConfiguradaException()
        : base(
            "No hay una impresora configurada en este equipo. " +
            "Ve a Configuración > Impresora y selecciona una.")
    {
    }
}
