import { convertToParamMap } from '@angular/router';
import { compactParams, paramsKey, readDate, readInt, readOption, readText } from './url-state';

describe('url-state', () => {
  it('builds the same key for the same params in any order, from objects or ParamMaps', () => {
    const fromObject = paramsKey({ status: 'Expired', serviceType: 'CTE', area: '' });
    const fromMap = paramsKey(convertToParamMap({ serviceType: 'CTE', status: 'Expired' }));
    expect(fromObject).toBe(fromMap);
    expect(paramsKey({ status: 'Expired' })).not.toBe(fromMap);
  });

  it('drops empty values and defaults', () => {
    expect(
      compactParams(
        { page: 1, pageSize: 25, sortBy: 'ExpiryDate', status: null, clientName: 'abc', area: '' },
        { page: 1, pageSize: 10, sortBy: 'ExpiryDate' },
      ),
    ).toEqual({ pageSize: '25', clientName: 'abc' });
  });

  it('reads only allowed, well-formed values from the URL', () => {
    const params = convertToParamMap({
      status: 'Expired',
      serviceType: 'XYZ',
      page: '3',
      pageSize: '5000',
      fromDate: '2026-12-01',
      toDate: '2026-02-30',
      clientName: '  abc  ',
    });

    expect(readOption(params, 'status', ['Active', 'ExpiringSoon', 'Expired'])).toBe('Expired');
    expect(readOption(params, 'serviceType', ['CTE', 'CCA', 'CGWA'])).toBeNull();
    expect(readInt(params, 'page', 1, 1, 100_000)).toBe(3);
    expect(readInt(params, 'pageSize', 10, 1, 100)).toBe(10);
    expect(readDate(params, 'fromDate')?.getDate()).toBe(1);
    expect(readDate(params, 'toDate')).toBeNull();
    expect(readText(params, 'clientName')).toBe('abc');
    expect(readText(params, 'missing')).toBe('');
  });
});
