using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("venta_detalles")]
    public class VentaDetalle : BaseModel
    {
        [PrimaryKey("id", false)]
        public string Id { get; set; }

        [Column("venta_id")]
        public string VentaId { get; set; }

        [Column("lote_id")]
        public string LoteId { get; set; }

        [Column("cantidad")]
        public int Cantidad { get; set; }

        [Column("precio_unitario")]
        public decimal PrecioUnitario { get; set; } // O decimal precio_unitario
    }
}