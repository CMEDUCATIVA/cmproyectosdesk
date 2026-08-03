-- El programa con el que se abre un guardado.
--
-- Al convertir una ventana vinculada en un guardado se conservaba la ruta pero no con qué
-- abrirla, así que una carpeta de trabajo del editor acababa abriéndose en el Explorador y
-- un documento en lo que Windows tuviera asociado. Lo vinculado no era «esta carpeta», era
-- «esta carpeta abierta en esto»: las dos mitades tienen que viajar juntas.
--
-- Esto arregla las filas que ya se habían convertido. Solo toca a las que saben las dos
-- cosas —un destino y un programa distinto de él— y que no tienen ya una preferencia puesta
-- por el usuario.
--
-- Se dejan fuera las páginas y los grupos de pestañas: ahí PreferredApplication no es una
-- ruta sino la clave de un navegador, y escribirle una ruta lo rompería.

UPDATE Resources
SET    PreferredApplication = ExecutablePath
WHERE  PreferredApplication IS NULL
  AND  ExecutablePath IS NOT NULL
  AND  Path IS NOT NULL
  AND  ExecutablePath <> Path
  AND  ResourceType NOT IN (1, 13);
