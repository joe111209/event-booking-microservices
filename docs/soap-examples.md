# SOAP 1.1 Request, Response & Fault Examples

Endpoint: `http://localhost:8080/soap/availability.svc`
WSDL: `http://localhost:8080/soap/availability.svc?wsdl`

## Valid SOAP 1.1 Request
```xml
<?xml version="1.0" encoding="utf-8"?>
<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/"
                  xmlns:avail="http://scm.university.edu/events/availability">
  <soapenv:Header/>
  <soapenv:Body>
    <avail:GetResourceAvailability>
      <avail:resourceId>4282-R1</avail:resourceId>
    </avail:GetResourceAvailability>
  </soapenv:Body>
</soapenv:Envelope>
```

## Valid SOAP 1.1 Response (after 2-seat REST booking)
```xml
<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <GetResourceAvailabilityResponse xmlns="http://scm.university.edu/events/availability">
      <GetResourceAvailabilityResult xmlns:a="http://scm.university.edu/events/availability"
                                      xmlns:i="http://www.w3.org/2001/XMLSchema-instance">
        <a:AvailableCapacity>4300</a:AvailableCapacity>
        <a:ResourceId>4282-R1</a:ResourceId>
        <a:TotalCapacity>4302</a:TotalCapacity>
      </GetResourceAvailabilityResult>
    </GetResourceAvailabilityResponse>
  </s:Body>
</s:Envelope>
```

## SOAP 1.1 Fault (Invalid Resource ID)
```xml
<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <s:Fault>
      <faultcode xmlns:a="http://schemas.microsoft.com/ws/2005/05/addressing/none">a:InternalServiceFault</faultcode>
      <faultstring xml:lang="en-US">Invalid resource ID 'UNKNOWN-R9': Unknown resource 'UNKNOWN-R9'.</faultstring>
    </s:Fault>
  </s:Body>
</s:Envelope>
```
