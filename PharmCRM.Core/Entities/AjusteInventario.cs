using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("ajustes_inventario")]
    public class AjusteInventario : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("lote_id")]
        public string? LoteId { get; set; }

        [Column("cantidad_variacion")]
        public int CantidadVariacion { get; set; }

        [Column("motivo")]
        public string? Motivo { get; set; }

        [Column("created_at")]
        public DateTime CreatedAt { get; set; }
    }
}