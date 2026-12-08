import { Component, inject, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { DispatchApi } from '../../core/dispatch-api.service';
import { errorMessage } from '../../core/feedback';
import { Delivery } from '../../core/models';
import { futureDateTime, minTrimmedLength, toDateTimeLocal } from './validators';

@Component({
  selector: 'app-create-delivery-panel',
  imports: [ReactiveFormsModule],
  template: `
    <h2>New delivery</h2>
    <p class="muted small">Tip: set the promised time 2-3 minutes ahead to watch it turn "At risk" and then "Late" without refreshing.</p>

    <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <label for="destination">Destination</label>
      <input id="destination" type="text" formControlName="destination" placeholder="House 1, Street 2, G-11, Islamabad" />
      @if (form.controls.destination.touched && form.controls.destination.invalid) {
        <div class="field-error">Destination is required (5-200 characters).</div>
      }

      <label for="promisedAt">Promised delivery time (your local time)</label>
      <input id="promisedAt" type="datetime-local" formControlName="promisedAt" />
      @if (form.controls.promisedAt.touched && form.controls.promisedAt.errors; as e) {
        @if (e['required'] || e['invalidDate']) { <div class="field-error">Promised time is required.</div> }
        @if (e['inPast']) { <div class="field-error">Promised time must be in the future.</div> }
        @if (e['tooFar']) { <div class="field-error">Promised time must be within the next 7 days.</div> }
      }

      @if (serverError()) {
        <div class="alert alert-error">{{ serverError() }}</div>
      }

      <div class="panel-actions">
        <button type="submit" class="btn btn-primary" [disabled]="submitting()">
          {{ submitting() ? 'Saving...' : 'Create delivery' }}
        </button>
        <button type="button" class="btn" (click)="cancelled.emit()">Cancel</button>
      </div>
    </form>
  `,
})
export class CreateDeliveryPanel {
  private readonly api = inject(DispatchApi);

  readonly saved = output<Delivery>();
  readonly cancelled = output<void>();

  protected readonly submitting = signal(false);
  protected readonly serverError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    destination: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, minTrimmedLength(5), Validators.maxLength(200)],
    }),
    promisedAt: new FormControl(toDateTimeLocal(new Date(Date.now() + 2 * 60 * 60 * 1000)), {
      nonNullable: true,
      validators: [Validators.required, futureDateTime(7)],
    }),
  });

  submit(): void {
    this.form.controls.promisedAt.updateValueAndValidity(); // "future" depends on the clock
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { destination, promisedAt } = this.form.getRawValue();
    this.submitting.set(true);
    this.serverError.set(null);

    // datetime-local is local time; send an ISO UTC string so the API stores UTC.
    this.api.createDelivery(destination.trim(), new Date(promisedAt).toISOString()).subscribe({
      next: (created) => this.saved.emit(created),
      error: (err) => {
        this.submitting.set(false);
        this.serverError.set(errorMessage(err));
      },
    });
  }
}
