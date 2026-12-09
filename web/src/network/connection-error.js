export class ConnectionError extends Error {
  constructor(code, message, options) {
    super(message, options);
    this.name = 'ConnectionError';
    this.code = code;
  }
}

export function formatError(error) {
  return error instanceof ConnectionError ? `${error.message} [${error.code}]` : `Ошибка браузера: ${error?.name || 'Error'}. ${error?.message || 'Нет описания.'}`;
}
