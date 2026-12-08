import { Component, OnInit, inject, input, output, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { DispatchApi } from '../../core/dispatch-api.service';
import { errorMessage, isConflict } from '../../core/feedback';
import { Delivery } from '../../core/models';
import { minTrimmedLength } from './validators';

@Component({
  selector: 'app-unassign-panel',
  imports: [ReactiveFormsModule],
  template: `
    <h2>Unassign driver - {{ delivery().reference }}</h2>
    <p class="muted">{{ delivery().destination }}</p>
    <p>
      Removes <strong>{{ delivery().driver?.name }}</strong> and puts the delivery back in the Pending queue.
      The previous driver stays in the history.
    </p>

    <form (submit)="$event.preventDefault(); submit()" novalidate>
      <label for="unassign-reason">Reason (required)</label>
      <textarea id="unassign-reason" rows="3" [formControl]="reason" placeholder="e.g. Customer asked to hold the parcel"></textarea>
      @if (reason.touched && reason.invalid) {
        <div class="field-error">A reason of 3-250 characters is required.</div>
      }

      @if (serverError()) {
        <div class="alert alert-error">{{ serverError() }}</div>
      }

      <div class="panel-actions">
        <button type="submit" class="btn btn-danger" [disabled]="submitting()">
          {{ submitting() ? 'Saving...' : 'Unassign' }}
        </button>
        <button type="button" class="btn" (click)="cancelled.emit()">Cancel</button>
      </div>
    </form>
  `,
})
export class UnassignPanel implements OnInit {
  private readonly api = inject(DispatchApi);

  readonly delivery = input.required<Delivery>();
  readonly saved = output<Delivery>();
  readonly conflicted = output<string>();
  readonly cancelled = output<void>();

  private baseVersion = 0;
  protected readonly submitting = signal(false);
  protected readonly serverError = signal<string | null>(null);
  protected readonly reason = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, minTrimmedLength(3), Validators.maxLength(250)],
  });

  ngOnInit(): void {
    this.baseVersion = this.delivery().version;
  }

  submit(): void {
    if (this.reason.invalid) {
      this.reason.markAsTouched();
      return;
    }
    this.submitting.set(true);
    this.serverError.set(null);
    this.api.unassign(this.delivery().id, this.reason.value.trim(), this.baseVersion).subscribe({
      next: (updated) => this.saved.emit(updated),
      error: (err) => {
        this.submitting.set(false);
        if (isConflict(err)) this.conflicted.emit(errorMessage(err));
        else this.serverError.set(errorMessage(err));
      },
    });
  }
}
