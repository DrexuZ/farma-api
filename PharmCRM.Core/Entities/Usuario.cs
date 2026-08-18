using Postgrest.Attributes;
using Postgrest.Models;

namespace PharmCRM.Core.Entities
{
    [Table("usuarios")]
    public class Usuario : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("username")]
        public string? Username { get; set; }

        [Column("nombre_completo")]
        public string? NombreCompleto { get; set; }

        [Column("pin_acceso")]
        public string? PinAcceso { get; set; }

        [Column("rol")]
        public string? Rol { get; set; }

        [Column("activo")]
        public bool Activo { get; set; }

        [Column("sucursal_id")]
        public string? SucursalId { get; set; }

        /// <summary>
        /// Hash SHA-256 (hex, minúsculas) de la contraseña de acceso.
        /// Login híbrido: usuario+contraseña para iniciar turno, PIN para abrir caja.
        /// </summary>
        [Column("password_hash")]
        public string? PasswordHash { get; set; }
    }
}