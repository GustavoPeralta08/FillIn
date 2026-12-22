import { HttpErrorResponse } from '@angular/common/http';

/** RFC 7807 problem details as the FillIn API returns them (with a machine-readable code). */
export interface ProblemDetails {
  readonly type?: string;
  readonly title?: string;
  readonly status?: number;
  readonly detail?: string;
  /** Stable error code, e.g. "slot_taken". Use it for logic; show `message`. */
  readonly code?: string;
  readonly errors?: Record<string, string[]>;
  /** Extra values of each error sit at the top level, e.g. retryAfterSeconds, remainingAttempts. */
  readonly [extension: string]: unknown;
}

/** An API failure, ready to show: `message` is already in Spanish. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
    readonly problem?: ProblemDetails,
  ) {
    super(message);
    this.name = 'ApiError';
  }

  static from(error: unknown): ApiError {
    if (error instanceof ApiError) return error;
    if (!(error instanceof HttpErrorResponse)) {
      return new ApiError(0, 'unknown', 'Algo salió mal. Probá de nuevo.');
    }

    if (error.status === 0) {
      return new ApiError(0, 'network', 'No pudimos conectarnos. Revisá tu conexión y probá de nuevo.');
    }

    const problem = typeof error.error === 'object' && error.error ? (error.error as ProblemDetails) : undefined;
    const message =
      problem?.detail ??
      problem?.title ??
      (error.status >= 500 ? 'Tuvimos un problema. Probá de nuevo en unos minutos.' : 'No pudimos completar la acción.');
    return new ApiError(error.status, problem?.code ?? `http_${error.status}`, message, problem);
  }
}
