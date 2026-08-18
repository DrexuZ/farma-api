using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    /// <summary>
    /// Sucursal de la cadena de farmacias.
    /// Cada sucursal opera con sus propios lotes/cajas/ventas, pero todo se
    /// centraliza en la misma base (Supabase) con aislamiento lógico por sucursal_id.
    /// </summary>
    [Table("sucursales")]
    public class Sucursal : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("codigo")]
        public string? Codigo { get; set; }

        [Column("nombre")]
        public string? Nombre { get; set; }

        [Column("ciudad")]
        public string? Ciudad { get; set; }

        [Column("departamento")]
        public string? Departamento { get; set; }

        [Column("direccion")]
        public string? Direccion { get; set; }

        [Column("telefono")]
        public string? Telefono { get; set; }

        [Column("activa")]
        public bool Activa { get; set; }

        [Column("created_at")]
        public DateTime? CreatedAt { get; set; }
    }
}