// No se recibe el secreto como parámetro. No usar storage ni telemetría.
export function limpiarFragmento(ruta) {
    if (location.pathname !== ruta) return;
    history.replaceState(history.state, "", location.pathname + location.search);
}
