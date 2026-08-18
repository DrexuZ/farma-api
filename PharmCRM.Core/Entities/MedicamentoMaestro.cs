using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    /// <summary>
    /// Diccionario maestro de medicamentos con registro sanitario en Bolivia.
    /// Fuente oficial: AGEMED (Agencia Estatal de Medicamentos y Tecnologías en Salud).
    /// Es una tabla de REFERENCIA (lectura). Solo la API con clave de servicio la modifica.
    /// </summary>
    [Table("medicamentos_maestros")]
    public class MedicamentoMaestro : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("codigo_registro")]
        public string? CodigoRegistro { get; set; }        // 'II' = importado, 'NN' = nacional

        [Column("numero_registro")]
        public int? NumeroRegistro { get; set; }           // Número de registro sanitario

        [Column("fecha_registro")]
        public DateTime? FechaRegistro { get; set; }

        [Column("nombre_comercial")]
        public string? NombreComercial { get; set; }

        [Column("nombre_generico")]
        public string? NombreGenerico { get; set; }

        [Column("forma_farmaceutica")]
        public string? FormaFarmaceutica { get; set; }

        [Column("concentracion")]
        public string? Concentracion { get; set; }

        [Column("laboratorio_fabricante")]
        public string? LaboratorioFabricante { get; set; }

        [Column("bajo_licencia")]
        public string? BajoLicencia { get; set; }

        [Column("para_terceros")]
        public string? ParaTerceros { get; set; }

        [Column("pais_origen")]
        public string? PaisOrigen { get; set; }

        [Column("empresa_importadora")]
        public string? EmpresaImportadora { get; set; }

        [Column("presentacion_envase")]
        public string? PresentacionEnvase { get; set; }

        [Column("tipo_venta")]
        public string? TipoVenta { get; set; }

        [Column("es_controlado")]
        public bool EsControlado { get; set; }
    }
}