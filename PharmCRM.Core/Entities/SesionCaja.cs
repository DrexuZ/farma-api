using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("sesiones_caja")]
    public class SesionCaja : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("usuario_id")]
        public string? UsuarioId { get; set; }

        [Column("monto_apertura")]
        public decimal MontoApertura { get; set; } // Este no lleva '?' porque siempre abrimos con dinero

        // 🔥 LA SOLUCIÓN: Agregamos '?' para que C# acepte los valores nulos mientras la caja está abierta
        [Column("monto_cierre")]
        public decimal? MontoCierre { get; set; }

        [Column("total_ventas")]
        public decimal? TotalVentas { get; set; }

        [Column("desfase")]
        public decimal? Desfase { get; set; }

        [Column("estado")]
        public string? Estado { get; set; }

        [Column("fecha_apertura")]
        public DateTime CreatedAt { get; set; }

        [Column("fecha_cierre")]
        public DateTime? FechaCierre { get; set; }

        [Column("sucursal_id")]
        public string? SucursalId { get; set; }
    }
}