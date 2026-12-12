---
target: proyecto completo (src/WingetUSoft/UI) tras pasos 1-5
total_score: 29
max_score: 40
na_heuristics: 
p0_count: 0
p1_count: 0
target_identity: "file:C:\\Users\\User\\Desktop\\Cursos y Proyectos\\11 - NET 10\\WingetUSoft\\src\\WingetUSoft\\UI"
timestamp: 2026-12-12T16-06-22Z
slug: src-wingetusoft-ui
---
Method: design review only (detector not applicable, native platform: WinUI 3 / XAML). Evidencia: 16 capturas reales tras los pasos 1-5 (claro/oscuro, escala 125 %, acento rojo) + XAML. Limpieza no capturada.

## Design Health Score
| # | Heuristic | Score | Key Issue |
|---|---|---|---|
| 1 | Visibility of System Status | 3 | Estado como cabecera del registro en todas las ventanas con lista; recuento una sola vez |
| 2 | Match System / Real World | 3 | Versiones crudas ("< 14.1.0.572"); "Fuente"/"Id" sin explicar |
| 3 | User Control and Freedom | 3 | Cancelar en lotes, Esc en Historial, marcas que sobreviven a la búsqueda |
| 4 | Consistency and Standards | 3 | Pies, selección y órdenes unificados; Buscar e Historial aún sin iconos en sus órdenes |
| 5 | Error Prevention | 3 | Confirmaciones con lista; "Actualizar todo" sigue siendo el primario |
| 6 | Recognition Rather Than Recall | 3 | "?" en la barra de título, "⋯" por fila, rótulo "Actividad" en la franja |
| 7 | Flexibility and Efficiency | 3 | Instalación en lote nueva; sin personalización de columnas |
| 8 | Aesthetic and Minimalist Design | 3 | Tabla principal de 6 a ~9 filas; una franja inferior en vez de dos |
| 9 | Error Recovery | 3 | Resumen único con motivos clasificados en instalar y desinstalar |
| 10 | Help and Documentation | 2 | Novedades legible con viñetas reales; sigue sin ayuda contextual |
| **Total** | | **29/40** | **Good** |

## Priority Issues
1. [P2] Órdenes sin icono en Buscar (Buscar, Instalar, Cancelar) e Historial (Exportar CSV), cuando la principal y Desinstalar ya los llevan. → /impeccable polish
2. [P2] Tras marcar resultados en Buscar, el botón de acento sigue siendo «Buscar»; la acción siguiente («Instalar seleccionados (2)») es secundaria. → /impeccable layout
3. [P2] Las filas no distinguen un salto de versión mayor de un parche; las versiones se muestran crudas. → /impeccable shape
4. [P3] Acerca de repite «WingetUSoft» en grande justo bajo el título «Acerca de WingetUSoft». → /impeccable distill
5. [P3] Sin ayuda contextual para «Fuente», «Id», «<» en versiones, «omitir esta versión». → /impeccable clarify

## Persona Red Flags
- Alex: resuelto el lote en Buscar y el espacio de la tabla; le falta ordenar o filtrar por tipo de salto de versión.
- Sam: foco visible y neutro donde el rojo confundía; viñetas de Novedades sin anunciar el «•».
- Jordan: la jerga de winget sigue sin explicarse.

## Minor Observations
- Limpieza no se verificó visualmente (el script no la captura).
- Historial con filtros deshabilitados cuando está vacío: correcto, pero «Exportar CSV…» deshabilitado no dice por qué.

## Questions to Consider
- ¿Debería «Instalar seleccionados» tomar el acento en cuanto hay marcas?
- ¿Una columna o etiqueta «Mayor/Menor/Parche» cambiaría qué se actualiza primero?
