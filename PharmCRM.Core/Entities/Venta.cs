using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("ventas")]
    public class Venta : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("sesion_caja_id")]
        public string? SesionCajaId { get; set; }

        [Column("cliente_id")]
        public string? ClienteId { get; set; }

        [Column("cliente_nombre")]
        public string? ClienteNombre { get; set; }

        [Column("cliente_nit_ci")]
        public string? ClienteNitCi { get; set; }

        [Column("total_venta")]
        public decimal TotalVenta { get; set; }

        [Column("tipo_pago")]
        public string? TipoPago { get; set; }

        [Column("es_facturada")]
        public bool EsFacturada { get; set; }

        [Column("siat_estado")]
        public string? SiatEstado { get; set; }

        [Column("siat_cuf")]
        public string? SiatCuf { get; set; }

        // 🔥 AQUÍ ESTÁ LA SOLUCIÓN: Mapeamos la fecha de creación de la BD
        [Column("created_at")]
        public DateTime CreatedAt { get; set; }

        [Column("sucursal_id")]
        public string? SucursalId { get; set; }
    }
}