const LOCK_NAME = "sgc.auth.operations.v1";

const CHANNEL_NAME = "sgc.auth.channel.v1";

const STATE_KEY = "sgc.auth.coordination.v1";

const LOGOUT_KEY = "sgc.auth.logoutPending.v1";

const TAB_ID = crypto.randomUUID();

let channel = null;

let dotNetReference = null;

let initialized = false;

// =====================================================
// 1. ESTADO COMPARTIDO NO SENSIBLE
// =====================================================

function readState() {
    const raw = localStorage.getItem(STATE_KEY);

    if (raw === null) {
        return {
            generation: "initial",
            pending: false,
            retryAfter: 0
        };
    }

    const state = JSON.parse(raw);

    if (
        typeof state.generation !== "string" ||
        typeof state.pending !== "boolean" ||
        typeof state.retryAfter !== "number"
    ) {
        throw new Error(
            "Estado de coordinación inválido."
        );
    }

    return state;
}

function writeState(state) {
    localStorage.setItem(
        STATE_KEY,
        JSON.stringify(state)
    );
}

// =====================================================
// 2. COMUNICACIÓN ENTRE PESTAÑAS
// =====================================================

function publish(type, generation) {
    channel?.postMessage({
        type: type,
        generation: generation,
        source: TAB_ID
    });
}

async function notifyDotNet(generation) {
    if (!dotNetReference) {
        return;
    }

    try {
        await dotNetReference.invokeMethodAsync(
            "ProcesarCambioExternoAsync",
            generation
        );
    } catch {
        // La instancia de Blazor podría estar cerrándose.
        // El estado persistido sigue disponible.
    }
}

function onStorageChanged(event) {
    if (
        event.key !== STATE_KEY &&
        event.key !== LOGOUT_KEY &&
        event.key !== null
    ) {
        return;
    }

    try {
        const state = readState();

        void notifyDotNet(state.generation);
    } catch {
        void notifyDotNet("invalid");
    }
}

function onChannelMessage(event) {
    const message = event.data;

    if (
        !message ||
        message.source === TAB_ID
    ) {
        return;
    }

    if (typeof message.generation !== "string") {
        return;
    }

    try {
        // Consultar el estado persistido actual.
        // No confiar únicamente en mensajes tardíos.

        const state = readState();

        void notifyDotNet(state.generation);
    } catch {
        void notifyDotNet("invalid");
    }
}

// =====================================================
// 3. INICIALIZACIÓN
// =====================================================

export function initialize(reference) {
    if (initialized) {
        return;
    }

    if (
        !window.isSecureContext ||
        !navigator.locks ||
        typeof BroadcastChannel === "undefined"
    ) {
        throw new Error(
            "El navegador no admite la coordinación segura."
        );
    }

    // Verificar disponibilidad de LocalStorage.

    const testKey = `sgc.auth.test.${TAB_ID}`;

    localStorage.setItem(testKey, "1");

    localStorage.removeItem(testKey);

    readState();

    dotNetReference = reference;

    channel = new BroadcastChannel(CHANNEL_NAME);

    channel.addEventListener(
        "message",
        onChannelMessage
    );

    window.addEventListener(
        "storage",
        onStorageChanged
    );

    initialized = true;
}

// =====================================================
// 4. EJECUTAR OPERACIÓN BAJO WEB LOCK
// =====================================================

export async function executeLocked(operationReference) {
    if (!initialized) {
        throw new Error(
            "Coordinación de autenticación no inicializada."
        );
    }

    return await navigator.locks.request(
        LOCK_NAME,
        { mode: "exclusive" },
        async () => {
            // El bloqueo permanece adquirido hasta que
            // .NET termine la operación completa.

            await operationReference.invokeMethodAsync(
                "EjecutarAsync"
            );
        }
    );
}

// =====================================================
// 5. CONSULTAR ESTADO ACTUAL
// =====================================================

export function getState() {
    return readState();
}

// =====================================================
// 6. INICIAR CAMBIO DE IDENTIDAD
// =====================================================

export function beginIdentityChange() {
    const state = {
        generation: crypto.randomUUID(),
        pending: true,
        retryAfter: 0
    };

    writeState(state);

    publish(
        "identity-changing",
        state.generation
    );

    return state.generation;
}

// =====================================================
// 7. FINALIZAR CAMBIO DE IDENTIDAD
// =====================================================

export function finishIdentityChange(generation) {
    const state = readState();

    if (state.generation !== generation) {
        throw new Error(
            "La generación de autenticación cambió."
        );
    }

    state.pending = false;

    state.retryAfter = 0;

    writeState(state);

    publish(
        "identity-changed",
        generation
    );
}

// =====================================================
// 8. CONTROL DE RENOVACIÓN
// =====================================================

export function beginRefresh(generation) {
    const state = readState();

    if (
        state.generation !== generation ||
        state.pending ||
        state.retryAfter > Date.now()
    ) {
        return false;
    }

    // Persistir antes de iniciar la petición.
    // Si se interrumpe la pestaña, otra instancia
    // no repetirá automáticamente la rotación.

    state.pending = true;

    writeState(state);

    return true;
}

export function finishRefresh(
    generation,
    retryAfterSeconds = 0
) {
    const state = readState();

    if (state.generation !== generation) {
        return false;
    }

    state.pending = false;

    state.retryAfter = retryAfterSeconds > 0
        ? Date.now() + retryAfterSeconds * 1000
        : 0;

    writeState(state);

    return true;
}

// =====================================================
// 9. LIBERAR RECURSOS
// =====================================================

export function dispose() {
    if (channel) {
        channel.removeEventListener(
            "message",
            onChannelMessage
        );

        channel.close();

        channel = null;
    }

    window.removeEventListener(
        "storage",
        onStorageChanged
    );

    dotNetReference = null;

    initialized = false;
}