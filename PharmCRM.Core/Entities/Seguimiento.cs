using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("seguimientos")]
    public class Seguimiento : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("entidad_tipo")]
        public string? EntidadTipo { get; set; }

        [Column("entidad_id")]
        public string? EntidadId { get; set; }

        [Column("fecha")]
        public DateTime? Fecha { get; set; }

        [Column("tipo")]
        public string? Tipo { get; set; }

        [Column("asunto")]
        public string? Asunto { get; set; }

        [Column("notas")]
        public string? Notas { get; set; }

        [Column("resultado")]
        public string? Resultado { get; set; }

        [Column("proximo_seguimiento")]
        public DateTime? ProximoSeguimiento { get; set; }
    }
}
