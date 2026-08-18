using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    /// <summary>
    /// Asignación de un usuario a una sucursal.
    /// Los roles de alto nivel (SUPER_ADMIN, ADMIN regional) pueden tener varias filas;
    /// los cajeros operan con una sola (usuarios.sucursal_id) y la caja queda atada a ella.
    /// </summary>
    [Table("usuario_sucursales")]
    public class UsuarioSucursal : BaseModel
    {
        [PrimaryKey("usuario_id", false)]
        public string? UsuarioId { get; set; }

        [PrimaryKey("sucursal_id", false)]
        public string? SucursalId { get; set; }

        /// <summary>Rol específico en esa sucursal (opcional; si es null hereda usuarios.rol).</summary>
        [Column("rol_local")]
        public string? RolLocal { get; set; }

        [Column("created_at")]
        public DateTime? CreatedAt { get; set; }
    }
}