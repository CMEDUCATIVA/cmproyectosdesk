-- Papel de sistema de un nodo.
--
-- Sustituye a la bandera IsProtected, que solo sabía decir «esto no se toca» pero no *qué*
-- era. Ahora hay dos clases de nodo especial —las columnas del tablero y la raíz del
-- entorno común de datos— y cada una se comporta distinto, así que hace falta saber cuál
-- es cuál y no solo que están protegidas.
--
-- La columna IsProtected se conserva y se sigue escribiendo para no romper una base creada
-- con la versión anterior si se abre con un binario antiguo.

ALTER TABLE Nodes ADD COLUMN NodeRole INTEGER NOT NULL DEFAULT 0;

-- Las columnas del tablero que ya existan pasan a declarar su papel.
UPDATE Nodes SET NodeRole = 1 WHERE IsProtected = 1;
