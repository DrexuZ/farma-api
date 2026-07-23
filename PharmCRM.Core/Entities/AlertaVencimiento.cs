using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    // Le indicamos que apunte a la vista SQL que acabamos de crear
    [Table("vista_alertas_vencimiento")]
    public class AlertaVencimiento : BaseModel
    {
        [Column("lote_id")]
        public string? LoteId { get; set; }

        [Column("producto_nombre")]
        public string? ProductoNombre { get; set; }

        [Column("stock")]
        public int Stock { get; set; }

        [Column("fecha_vencimiento")]
        public DateTime FechaVencimiento { get; set; }

        [Column("dias_restantes")]
        public int DiasRestantes { get; set; }
    }
}