namespace NovaCoreESDM.Models.Ventas;

public static class FormasPagoPos
{
    public const int Efectivo = 1;
    public const int Transferencia = 3;
    public const int TarjetaCredito = 4;
    public const int TarjetaDebito = 18;

    /// <summary>
    /// Depósito bancario: NO es otra forma de pago del catálogo SAT. Se manda
    /// como transferencia (id 3, clave 03) con tipo_transferencia = "DEPOSITO";
    /// el servidor lo desglosa aparte (sigue sumado en «transferencias»).
    /// </summary>
    public const string TipoDeposito = "DEPOSITO";
    public const string TipoTransferencia = "TRANSFERENCIA";
}
