import { Injectable } from '@angular/core';
import { ApiBase } from './api-base';
import type {
  ContactChangeConfirmRequest,
  ContactChangeRequest,
  OtpRequestedResponse,
  ProfileResponse,
  UpdatePadelCategoryRequest,
  UpdatePaymentAliasRequest,
  UpdateProfileRequest,
} from './models/identity';

/** /api/me */
@Injectable({ providedIn: 'root' })
export class ProfileApi extends ApiBase {
  get() {
    return this.http.get<ProfileResponse>(this.url('/api/me'));
  }

  update(request: UpdateProfileRequest) {
    return this.http.put<ProfileResponse>(this.url('/api/me'), request);
  }

  /** Profile photo (JPG, PNG or WebP; the API checks type and size). */
  uploadAvatar(file: Blob) {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<ProfileResponse>(this.url('/api/me/avatar'), form);
  }

  removeAvatar() {
    return this.http.delete<ProfileResponse>(this.url('/api/me/avatar'));
  }

  requestContactChange(request: ContactChangeRequest) {
    return this.http.post<OtpRequestedResponse>(this.url('/api/me/contact/change'), request);
  }

  /** Only without an SMS provider: set the phone directly (unverified), or clear it with null. */
  setPhone(phone: string | null) {
    return this.http.put<ProfileResponse>(this.url('/api/me/phone'), { phone });
  }

  confirmContactChange(request: ContactChangeConfirmRequest) {
    return this.http.post<ProfileResponse>(this.url('/api/me/contact/confirm'), request);
  }

  updatePadelCategory(request: UpdatePadelCategoryRequest) {
    return this.http.put<ProfileResponse>(this.url('/api/me/padel-category'), request);
  }

  updatePaymentAlias(request: UpdatePaymentAliasRequest) {
    return this.http.put<ProfileResponse>(this.url('/api/me/payment-alias'), request);
  }
}
