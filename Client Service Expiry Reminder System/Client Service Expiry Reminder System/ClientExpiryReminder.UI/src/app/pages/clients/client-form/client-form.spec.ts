import { describe, expect, it } from 'vitest';
import { toControlPath } from './client-form';

describe('toControlPath', () => {
  it('maps the API error keys of other-service rows onto form paths', () => {
    expect(toControlPath('OtherServices[1].ServiceName')).toBe('otherServices.1.serviceName');
    expect(toControlPath('otherServices[0].expiryDate')).toBe('otherServices.0.expiryDate');
  });

  it('leaves plain field names alone apart from the first letter', () => {
    expect(toControlPath('ClientName')).toBe('clientName');
    expect(toControlPath('cteExpiryDate')).toBe('cteExpiryDate');
  });
});
