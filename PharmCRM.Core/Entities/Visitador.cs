using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("visitadores")]
    public class Visitador : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("nombre")]
        public string? Nombre { get; set; }

        [Column("empresa")]
        public string? Empresa { get; set; }

        [Column("telefono")]
        public string? Telefono { get; set; }

        [Column("email")]
        public string? Email { get; set; }

        [Column("zona")]
        public string? Zona { get; set; }

        [Column("activo")]
        public bool Activo { get; set; }
    }
}
