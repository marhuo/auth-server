import { distinct, toMap } from '#lib/utils/collectionUtils.ts';
import type {
	KeysetPagedListDto,
	KeysetPagedListRequest,
	OrganizationCreateRequest,
	OrganizationDomainCreateRequest,
	OrganizationDomainDto,
	OrganizationDto,
	OrganizationSuspendRequest,
	OrganizationUpdateRequest
} from './generated';
import { httpDelete, httpGet, httpGetOrNull, httpPost, httpPut } from './httpClient';

export const getOrganizationPagedList = (params: KeysetPagedListRequest) =>
	httpGet<KeysetPagedListDto<OrganizationDto>>('/organization', params);

export const getOrganizationById = (id: string) =>
	httpGetOrNull<OrganizationDto>(`/organization/${id}`);

export const getOrganizationsByIds = (ids: string[]) =>
	ids.length === 0
		? Promise.resolve<OrganizationDto[]>([])
		: httpPost<OrganizationDto[]>('/organization/by-ids', ids);

export const getOrganizationMapByIds = async (ids: string[]) => {
	const organizations = await getOrganizationsByIds(distinct(ids));
	return toMap(
		organizations,
		(organization) => organization.id,
		(organization) => organization
	);
};

export const createOrganization = (request: OrganizationCreateRequest) =>
	httpPost<string>('/organization', request);

export const updateOrganization = (request: OrganizationUpdateRequest) =>
	httpPut<void>('/organization', request);

export const suspendOrganization = (request: OrganizationSuspendRequest) =>
	httpPost<void>('/organization/suspend', request);

export const unsuspendOrganization = (id: string) =>
	httpPost<void>(`/organization/${id}/unsuspend`);

export const deleteOrganization = (id: string) => httpDelete(`/organization/${id}`);

export const getOrganizationDomains = (id: string) =>
	httpGet<OrganizationDomainDto[]>(`/organization/${id}/domain`);

export const createOrganizationDomain = (request: OrganizationDomainCreateRequest) =>
	httpPost<OrganizationDomainDto>('/organization/domain', request);

export const verifyOrganizationDomain = (organizationId: string, domainId: string) =>
	httpPost<OrganizationDomainDto>(`/organization/${organizationId}/domain/${domainId}/verify`);

export const deleteOrganizationDomain = (organizationId: string, domainId: string) =>
	httpDelete(`/organization/${organizationId}/domain/${domainId}`);
