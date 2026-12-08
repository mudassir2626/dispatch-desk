import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/** Like minLength, but ignores leading/trailing spaces (so "   " is not a valid reason). Mirrors the API rule. */
export function minTrimmedLength(min: number): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = (control.value ?? '') as string;
    return value.trim().length >= min ? null : { minTrimmedLength: { requiredLength: min } };
  };
}

/** datetime-local value must be in the future and within maxDays (mirrors Delivery.Create on the server). */
export function futureDateTime(maxDays: number): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    if (!control.value) return null;
    const time = new Date(control.value as string).getTime();
    if (Number.isNaN(time)) return { invalidDate: true };
    const now = Date.now();
    if (time <= now) return { inPast: true };
    if (time > now + maxDays * 24 * 60 * 60 * 1000) return { tooFar: true };
    return null;
  };
}

/** Formats a Date for <input type="datetime-local"> in the browser's local time zone. */
export function toDateTimeLocal(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}
