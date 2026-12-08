import { DatePipe } from '@angular/common';
import { Component, inject, input, output, signal } from '@angular/core';
import { DispatchApi } from '../../core/dispatch-api.service';
import { ToastService, errorMessage, isConflict } from '../../core/feedback';
import { Driver } from '../../core/models';

@Component({
  selector: 'app-drivers-panel',
  imports: [DatePipe],
  template: `
    <section class="card">
      <h2>Drivers</h2>
      @if (!canManage()) {
        <p class="muted small">Only a supervisor can change driver availability.</p>
      }
      <table class="table compact">
        <thead>
          <tr><th>Driver</th><th>Availability</th><th>Active</th>@if (canManage()) { <th></th> }</tr>
        </thead>
        <tbody>
          @for (d of drivers(); track d.id) {
            <tr>
              <td>{{ d.name }}<div class="muted small">{{ d.phone }}</div></td>
              <td>
                <span class="badge" [class.success]="d.availability === 'Available'" [class.danger]="d.availability === 'Unavailable'">
                  {{ d.availability }}
                </span>
                <div class="muted small">since {{ d.availabilityChangedAt | date: 'HH:mm' }}</div>
              </td>
              <td>{{ d.activeDeliveries }}</td>
              @if (canManage()) {
                <td>
                  <button type="button" class="btn btn-small" [disabled]="busyId() === d.id" (click)="toggle(d)">
                    {{ d.availability === 'Available' ? 'Mark unavailable' : 'Mark available' }}
                  </button>
                </td>
              }
            </tr>
          }
        </tbody>
      </table>
    </section>
  `,
})
export class DriversPanel {
  private readonly api = inject(DispatchApi);
  private readonly toast = inject(ToastService);

  readonly drivers = input.required<Driver[]>();
  readonly canManage = input(false);
  readonly changed = output<void>();

  protected readonly busyId = signal<number | null>(null);

  toggle(driver: Driver): void {
    const target = driver.availability === 'Available' ? 'Unavailable' : 'Available';
    this.busyId.set(driver.id);
    this.api.setDriverAvailability(driver.id, target, driver.version).subscribe({
      next: (d) => {
        this.busyId.set(null);
        this.toast.success(
          target === 'Unavailable'
            ? `${d.name} is now unavailable. Their deliveries stay on the board, flagged for reassignment.`
            : `${d.name} is available again.`,
        );
        this.changed.emit();
      },
      error: (err) => {
        this.busyId.set(null);
        if (isConflict(err)) this.toast.warning(errorMessage(err));
        else this.toast.error(errorMessage(err));
        this.changed.emit();
      },
    });
  }
}
