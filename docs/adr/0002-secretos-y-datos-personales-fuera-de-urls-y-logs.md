# Secretos y datos personales fuera de URLs y logs

Las URLs acaban en historiales, proxies y telemetría. Por eso el token de activación viaja en el fragmento del enlace (`/auth/activar#token=…`), que no llega al servidor, y se canjea por `POST`; la base guarda solo su hash SHA-256. Por lo mismo, la búsqueda por Carnet de Identidad es un `POST` aunque solo lea, y responde `no-store`.

## Consequences

- No se registran tokens, enlaces, contraseñas, correos, Carnets de Identidad ni mensajes de excepción que puedan contenerlos; basta el tipo de excepción.
- La captura de cuerpos HTTP y de parámetros SQL debe seguir desactivada en la aplicación, el proxy y la telemetría de estos flujos.
- El proveedor de correo no debe reescribir los enlaces para medir clics.
- Los errores de activación son deliberadamente genéricos: no distinguen un token desconocido, vencido o usado.
