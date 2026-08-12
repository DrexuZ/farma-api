using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("proveedores_medicos")]
    public class ProveedorMedico : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("nombre")]
        public string? Nombre { get; set; }

        [Column("tipo")]
        public string? Tipo { get; set; }

        [Column("contacto_principal")]
        public string? ContactoPrincipal { get; set; }

        [Column("telefono")]
        public string? Telefono { get; set; }

        [Column("email")]
        public string? Email { get; set; }

        [Column("direccion")]
        public string? Direccion { get; set; }

        [Column("activo")]
        public bool Activo { get; set; }
    }
}
