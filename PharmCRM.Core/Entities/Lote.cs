using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("lotes")]
    public class Lote : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("producto_id")]
        public string? ProductoId { get; set; }

        [Column("numero_lote")]
        public string? NumeroLote { get; set; }

        [Column("fecha_vencimiento")]
        public DateTime FechaVencimiento { get; set; }

        [Column("stock_actual")]
        public int StockActual { get; set; }

        [Column("costo_unitario")]
        public decimal CostoUnitario { get; set; }

        [Column("sucursal_id")]
        public string? SucursalId { get; set; }
    }
}