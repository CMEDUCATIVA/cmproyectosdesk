-- Columnas fijas del tablero (Nuevo, En proceso, Completado).
--
-- Se marcan con una bandera en el propio nodo en vez de reconocerlas por su nombre: el
-- usuario puede renombrarlas, y si la identidad dependiera del texto dejarían de estar
-- protegidas en cuanto las llamara de otra forma.

ALTER TABLE Nodes ADD COLUMN IsProtected INTEGER NOT NULL DEFAULT 0;
