using System;
using System.Collections.Generic;

namespace PharmCRM.Core.DTOs
{
    public class VentaRequestDTO
    {
        public string? ClienteId { get; set; }

        // 🔥 AGREGAMOS EL ID DE LA SESIÓN AQUÍ
        public string? SesionCajaId { get; set; }

        public string ClienteNombre { get; set; } = "Cliente Menor";
        public string ClienteNitCi { get; set; } = "0";
        public string TipoPago { get; set; } = "EFECTIVO"; // EFECTIVO, QR, TARJETA
        public List<DetalleVentaDTO> Detalles { get; set; } = new();
    }

    public class DetalleVentaDTO
    {
        public Guid LoteId { get; set; }
        public int Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
    }

    public class FacturaResponseDTO
    {
        public bool Success { get; set; }
        public string EstadoSiat { get; set; } = string.Empty;
        public string Cuf { get; set; } = string.Empty;
        public string NumeroFactura { get; set; } = string.Empty;
        public string EnlacePdfSimulado { get; set; } = string.Empty;
        public string CadenaQrSimulada { get; set; } = string.Empty;
    }
}