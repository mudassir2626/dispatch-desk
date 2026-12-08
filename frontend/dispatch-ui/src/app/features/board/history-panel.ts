import { DatePipe } from '@angular/common';
import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { DispatchApi } from '../../core/dispatch-api.service';
import { errorMessage } from '../../core/feedback';
import { Delivery, HistoryEntry } from '../../core/models';

@Component({
  selector: 'app-history-panel',
  imports: [DatePipe],
  template: `
    <h2>History - {{ delivery().reference }}</h2>
    <p class="muted">{{ delivery().destination }}</p>

    @if (error()) {
      <div class="alert alert-error">{{ error() }}</div>
    }

    <ol class="timeline">
      @for (h of history(); track h.id) {
        <li class="event-{{ h.eventType.toLowerCase() }}">
          <div class="timeline-head">
            <strong>{{ h.description }}</strong>
            <span class="muted small">{{ h.occurredAt | date: 'MMM d, HH:mm:ss' }}</span>
          </div>
          @if (h.reason) {
            <div class="timeline-reason">"{{ h.reason }}"</div>
          }
          <div class="muted small">by {{ h.performedBy }} ({{ h.performedByRole }})</div>
        </li>
      } @empty {
        @if (!error()) { <li class="muted">Loading...</li> }
      }
    </ol>

    <div class="panel-actions">
      <button type="button" class="btn" (click)="closed.emit()">Close</button>
    </div>
  `,
})
export class HistoryPanel {
  private readonly api = inject(DispatchApi);

  readonly delivery = input.required<Delivery>();
  readonly closed = output<void>();

  protected readonly history = signal<HistoryEntry[]>([]);
  protected readonly error = signal<string | null>(null);

  constructor() {
    // Reload whenever the delivery changes (new version arrives through polling).
    effect(() => {
      const id = this.delivery().id;
      void this.delivery().version;
      untracked(() => this.load(id));
    });
  }

  private load(id: number): void {
    this.api.getHistory(id).subscribe({
      next: (entries) => {
        this.history.set(entries);
        this.error.set(null);
      },
      error: (err) => this.error.set(errorMessage(err)),
    });
  }
}
