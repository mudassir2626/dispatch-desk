import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { DispatchApi } from '../../core/dispatch-api.service';
import { errorMessage, isConflict } from '../../core/feedback';
import { AssignMode, Delivery, Driver } from '../../core/models';
import { minTrimmedLength } from './validators';

const TITLES: Record<AssignMode, string> = {
  assign: 'Assign driver',
  reassign: 'Reassign driver',
  handover: 'In-transit handover (supervisor)',
};

@Component({
  selector: 'app-assign-panel',
  imports: [ReactiveFormsModule],
  template: `
    <h2>{{ title() }} - {{ delivery().reference }}</h2>
    <p class="muted">{{ delivery().destination }}</p>

    <p>
      Status: <span class="badge status-{{ delivery().status.toLowerCase() }}">{{ delivery().statusLabel }}</span>
      @if (delivery().driver; as current) {
        &nbsp;Current driver: <strong>{{ current.name }}</strong>
        @if (current.availability === 'Unavailable') {
          <span class="badge danger">unavailable</span>
        }
      }
    </p>

    @if (mode() === 'handover') {
      <div class="alert alert-warning">
        This delivery is already In Transit and the customer may have been notified. The handover is recorded
        in the history so customer support can follow up.
      </div>
    }

    @if (changedMeanwhile()) {
      <div class="alert alert-warning">
        This delivery was updated by someone else after you opened this panel. Saving will be rejected -
        close and reopen to see the latest state.
      </div>
    }

    <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <label for="driver">Driver</label>
      <select id="driver" formControlName="driverId">
        <option [ngValue]="null" disabled>- select a driver -</option>
        @for (d of sortedDrivers(); track d.id) {
          <option [ngValue]="d.id" [disabled]="d.availability === 'Unavailable' || d.id === delivery().driver?.id">
{{ driverLabel(d) }}</option>
        }
      </select>
      @if (form.controls.driverId.touched && form.controls.driverId.invalid) {
        <div class="field-error">Please select an available driver.</div>
      }

      <label for="reason">Reason {{ reasonRequired() ? '(required)' : '(optional)' }}</label>
      <textarea id="reason" rows="3" formControlName="reason"
                [placeholder]="reasonRequired() ? 'e.g. Driver called in sick' : 'Optional note'"></textarea>
      @if (form.controls.reason.touched && form.controls.reason.errors; as e) {
        @if (e['required'] || e['minTrimmedLength']) {
          <div class="field-error">A reason of at least 3 characters is required.</div>
        }
        @if (e['maxlength']) {
          <div class="field-error">Reason must be at most 250 characters.</div>
        }
      }

      @if (serverError()) {
        <div class="alert alert-error">{{ serverError() }}</div>
      }

      <div class="panel-actions">
        <button type="submit" class="btn btn-primary" [disabled]="submitting()">
          {{ submitting() ? 'Saving...' : title() }}
        </button>
        <button type="button" class="btn" (click)="cancelled.emit()">Cancel</button>
      </div>
    </form>
  `,
})
export class AssignPanel implements OnInit {
  private readonly api = inject(DispatchApi);

  /** Live row from the board (keeps updating while the panel is open). */
  readonly delivery = input.required<Delivery>();
  readonly drivers = input.required<Driver[]>();

  readonly saved = output<Delivery>();
  readonly conflicted = output<string>();
  readonly cancelled = output<void>();

  /** Version the operator saw when opening the panel - sent as expectedVersion (optimistic concurrency). */
  protected readonly baseVersion = signal(0);
  protected readonly mode = signal<AssignMode>('assign');
  protected readonly submitting = signal(false);
  protected readonly serverError = signal<string | null>(null);

  protected readonly title = computed(() => TITLES[this.mode()]);
  protected readonly reasonRequired = computed(() => this.mode() !== 'assign');
  protected readonly changedMeanwhile = computed(() => this.delivery().version !== this.baseVersion());
  protected readonly sortedDrivers = computed(() =>
    [...this.drivers()].sort(
      (a, b) =>
        Number(a.availability === 'Unavailable') - Number(b.availability === 'Unavailable') ||
        a.activeDeliveries - b.activeDeliveries ||
        a.name.localeCompare(b.name),
    ),
  );

  protected readonly form = new FormGroup({
    driverId: new FormControl<number | null>(null, Validators.required),
    reason: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(250)] }),
  });

  ngOnInit(): void {
    const d = this.delivery();
    this.baseVersion.set(d.version);
    this.mode.set(d.actions.canHandover ? 'handover' : d.actions.canReassign ? 'reassign' : 'assign');
    if (this.reasonRequired()) {
      this.form.controls.reason.addValidators([Validators.required, minTrimmedLength(3)]);
      this.form.controls.reason.updateValueAndValidity();
    }
  }

  protected driverLabel(d: Driver): string {
    if (d.availability === 'Unavailable') return `${d.name} (unavailable)`;
    if (d.id === this.delivery().driver?.id) return `${d.name} (current)`;
    return `${d.name} - ${d.activeDeliveries} active`;
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { driverId, reason } = this.form.getRawValue();
    this.submitting.set(true);
    this.serverError.set(null);

    this.api.assignDriver(this.delivery().id, driverId!, reason.trim() || null, this.baseVersion()).subscribe({
      next: (updated) => this.saved.emit(updated),
      error: (err) => {
        this.submitting.set(false);
        if (isConflict(err)) this.conflicted.emit(errorMessage(err));
        else this.serverError.set(errorMessage(err));
      },
    });
  }
}
