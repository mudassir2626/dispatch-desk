import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';

/** Turns any API error (ProblemDetails / ValidationProblemDetails / network) into one readable sentence. */
export function errorMessage(err: unknown): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) {
      return 'Cannot reach the server. Is the API running on http://localhost:5080?';
    }
    const body = err.error as { detail?: string; title?: string; errors?: Record<string, string[]> } | null;
    if (body && typeof body === 'object') {
      if (body.errors) {
        const messages = Object.values(body.errors).flat();
        if (messages.length) return messages.join(' ');
      }
      if (body.detail) return body.detail;
      if (body.title) return body.title;
    }
    return `Request failed (HTTP ${err.status}).`;
  }
  return 'Unexpected error.';
}

export function errorCode(err: unknown): string | undefined {
  return err instanceof HttpErrorResponse ? (err.error as { code?: string } | null)?.code : undefined;
}

export function isConflict(err: unknown): boolean {
  return err instanceof HttpErrorResponse && err.status === 409;
}

export interface Toast {
  id: number;
  kind: 'success' | 'error' | 'warning' | 'info';
  text: string;
}

@Injectable({ providedIn: 'root' })
export class ToastService {
  private nextId = 1;
  readonly toasts = signal<Toast[]>([]);

  success(text: string) { this.show('success', text); }
  error(text: string) { this.show('error', text, 8000); }
  warning(text: string) { this.show('warning', text, 8000); }
  info(text: string) { this.show('info', text); }

  dismiss(id: number) {
    this.toasts.update((list) => list.filter((t) => t.id !== id));
  }

  private show(kind: Toast['kind'], text: string, ms = 4500) {
    const id = this.nextId++;
    this.toasts.update((list) => [...list, { id, kind, text }]);
    setTimeout(() => this.dismiss(id), ms);
  }
}
