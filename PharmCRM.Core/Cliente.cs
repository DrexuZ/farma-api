using Postgrest.Attributes;
using Postgrest.Models;

namespace PharmCRM.Core.Entities
{
    [Table("clientes")]
    public class Cliente : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("ci_nit")]
        public string? CiNit { get; set; }

        [Column("nombre_completo")]
        public string? NombreCompleto { get; set; }

        [Column("telefono")]
        public string? Telefono { get; set; }

        [Column("email")]
        public string? Email { get; set; }

        [Column("notas")]
        public string? Notas { get; set; }

        // 🔥 Fechas eliminadas del modelo C# para evitar errores de parseo.
        // Supabase se encargará de ellas en la base de datos automáticamente.
    }
}