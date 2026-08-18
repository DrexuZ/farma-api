using Postgrest.Attributes;
using Postgrest.Models;
using System;

namespace PharmCRM.Core.Entities
{
    [Table("productos")]
    public class Producto : BaseModel
    {
        [PrimaryKey("id", false)]
        public string? Id { get; set; }

        [Column("sku")]
        public string? Sku { get; set; }

        [Column("codigo_barras")]
        public string? CodigoBarras { get; set; }

        [Column("nombre_comercial")]
        public string? NombreComercial { get; set; }

        [Column("nombre_generico")]
        public string? NombreGenerico { get; set; }

        [Column("concentracion")]
        public string? Concentracion { get; set; }

        [Column("presentacion")]
        public string? Presentacion { get; set; }

        [Column("precio_venta")]
        public decimal PrecioVenta { get; set; }

        [Column("stock_minimo")]
        public int StockMinimo { get; set; }

        [Column("controlado")]
        public bool Controlado { get; set; }

        [Column("foto_url")]
        public string? FotoUrl { get; set; }

        [Column("categoria_id")]
        public string? CategoriaId { get; set; }

        [Column("marca")]
        public string? Marca { get; set; }

        [Column("distribuidor")]
        public string? Distribuidor { get; set; }

        [Column("pais_origen")]
        public string? PaisOrigen { get; set; }

        [Column("registro_sanitario")]
        public string? RegistroSanitario { get; set; }

        [Column("composicion")]
        public string? Composicion { get; set; }

        [Column("precio_compra")]
        public decimal PrecioCompra { get; set; }

        [Column("fecha_actualizacion_precio")]
        public DateTime? FechaActualizacionPrecio { get; set; }

        [Column("sucursal_id")]
        public string? SucursalId { get; set; }

        // 🔥 SOLUCIÓN: Ocultamos el JSONB a C# para evitar que el deserializador colapse
        // [Column("metadata_adicional")]
        // public string? MetadataAdicional { get; set; }

        // (Las fechas tampoco las necesitamos en el catálogo, Supabase las maneja solo)
        // [Column("created_at")]
        // public DateTime CreatedAt { get; set; }

        // [Column("updated_at")]
        // public DateTime UpdatedAt { get; set; }
    }
}