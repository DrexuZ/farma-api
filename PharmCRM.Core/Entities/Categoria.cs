using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("categorias")]
    public class Categoria : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("nombre")]
        public string? Nombre { get; set; }

        [Column("icono")]
        public string? Icono { get; set; }

        [Column("orden")]
        public int Orden { get; set; }

        // (Las fechas no se necesitan en el catálogo, Supabase las maneja solo)
        // [Column("created_at")]
        // public DateTime CreatedAt { get; set; }
    }
}
