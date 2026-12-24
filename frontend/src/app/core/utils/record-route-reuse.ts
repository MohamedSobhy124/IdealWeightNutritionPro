import { Injectable } from '@angular/core';
import { ActivatedRouteSnapshot, BaseRouteReuseStrategy } from '@angular/router';

/**
 * Angular keeps the same page component when only the number in the address changes, so a page that
 * reads its id once would go on showing the first record. Routes marked `data: { pagePerRecord: true }`,
 * and everything below them, get a new page for each record instead: no form, dialog or error is
 * carried over. Pages that follow `paramMap` themselves do not need it.
 */
@Injectable()
export class RecordRouteReuseStrategy extends BaseRouteReuseStrategy {
  override shouldReuseRoute(future: ActivatedRouteSnapshot, current: ActivatedRouteSnapshot): boolean {
    if (!super.shouldReuseRoute(future, current)) return false;
    return !future.pathFromRoot.some((route) => route.data['pagePerRecord']) || sameParams(future.params, current.params);
  }
}

function sameParams(a: ActivatedRouteSnapshot['params'], b: ActivatedRouteSnapshot['params']): boolean {
  const keys = Object.keys(a);
  return keys.length === Object.keys(b).length && keys.every((key) => a[key] === b[key]);
}
