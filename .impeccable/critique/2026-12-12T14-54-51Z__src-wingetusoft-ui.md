---
target: proyecto completo (src/WingetUSoft/UI) con capturas reales
total_score: 28
max_score: 40
na_heuristics: 
p0_count: 0
p1_count: 1
target_identity: "file:C:\\Users\\User\\Desktop\\Cursos y Proyectos\\11 - NET 10\\WingetUSoft\\src\\WingetUSoft\\UI"
timestamp: 2026-12-12T14-54-51Z
slug: src-wingetusoft-ui
---
Method: design review only (detector not applicable, native platform: WinUI 3 / XAML). Evidencia: 16 capturas reales v1.15.0 (claro/oscuro, escala 125 %, acento rojo) + XAML. Cleanup no capturada.

## Design Health Score
| # | Heuristic | Score | Key Issue |
|---|---|---|---|
| 1 | Visibility of System Status | 3 | Barra de estado y recuentos claros; columna Estado vacía en reposo |
| 2 | Match System / Real World | 3 | Notas ya legibles; versiones crudas ("< 14.1.0.572") |
| 3 | User Control and Freedom | 3 | Cancelar, Esc, confirmaciones |
| 4 | Consistency and Standards | 3 | Peligro en contorno resuelto; pies de ventana distintos y tres modelos de selección |
| 5 | Error Prevention | 3 | Confirmaciones; "Actualizar todo" sigue siendo el primario |
| 6 | Recognition Rather Than Recall | 3 | "⋯" visible por fila; Ayuda/Herramientas en menús |
| 7 | Flexibility and Efficiency | 3 | Atajos, SplitButton, lotes; Buscar sin instalación múltiple |
| 8 | Aesthetic and Minimalist Design | 2 | Cromo vertical deja la tabla en 6 de 25 filas |
| 9 | Error Recovery | 3 | Motivos clasificados + resumen único (no visto en vivo) |
| 10 | Help and Documentation | 2 | Buenas descripciones; sin ayuda contextual |
| **Total** | | **28/40** | **Good (borde inferior)** |

## Priority Issues
1. [P1] Tabla principal sin espacio: 6 de 25 filas visibles; "Ayuda" huérfana en segunda línea; franja de pista permanente; estado + registro = dos franjas apiladas. Fix: Ayuda a barra de título/Herramientas, filtros en la línea de acciones, pista solo hasta el primer uso, fundir estado con cabecera de Actividad. → /impeccable layout
2. [P2] Acento rojo en el subrayado de foco del buscador de Desinstalar se lee como error. Fix: foco neutro solo en Desinstalar. → /impeccable colorize
3. [P2] Pies de ventana inconsistentes (Historial con Cerrar y sin estado; Buscar/Desinstalar con registro+estado sin Cerrar); Buscar muestra el recuento dos veces. → /impeccable distill
4. [P2] Tres modelos de selección: casillas en principal y Desinstalar, fila única en Buscar ("Instalar seleccionado"). Fix: casillas e "Instalar seleccionados (n)". → /impeccable shape
5. [P3] Configuración corta el contenido detrás del pie sin separador. → /impeccable polish

## Persona Red Flags
- Alex: sin instalación múltiple en Buscar; 6 filas visibles; Ayuda ocupa una línea.
- Sam: foco visible y cabeceras como botones (bien); cabecera de tabla con poco contraste en oscuro.
- Jordan: "Fuente", "Id" y "<" en versiones sin explicar; la pista menciona "omitir esta versión" sin explicarlo.

## Minor Observations
- Columna Estado vacía en reposo (~100 px).
- Fuente en blanco para programas fuera de winget en Desinstalar.
- "Recargar lista" sin icono.
- Novedades: viñetas "•" manuales, corte a mitad de línea.
- Acento usado como decoración (versión, nombre en Acerca de).

## Questions to Consider
- ¿Resumen en la cabecera de la tabla ("25 actualizaciones · 3 mayores")?
- ¿Bastan Consultar / Actualizar ▾ / Herramientas?
- ¿Qué haría falta para confiar en "Actualizar todo" sin revisar 25 filas?
